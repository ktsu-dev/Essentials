// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials;

using System;
using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Reads a stream a chunk at a time through a pooled buffer, for the providers whose stream paths transform or
/// hash each byte in place.
/// </summary>
/// <remarks>
/// Linked into the FNV hash and the Xor, Caesar and BitRotate obfuscation providers rather than placed in the
/// interfaces package. The base <see cref="Stream.ReadByte"/> and <see cref="Stream.WriteByte"/> allocate and
/// make a call per byte on any stream that does not override them, which cost eleven times as long and 32 bytes
/// of garbage per byte (issue #91).
/// </remarks>
internal static class StreamChunks
{
	/// <summary>How many bytes are read at a time.</summary>
	internal const int BufferSize = 81920;

	/// <summary>Receives one chunk, which it may change in place.</summary>
	/// <param name="chunk">The bytes read.</param>
	internal delegate void ChunkAction(Span<byte> chunk);

	/// <summary>
	/// Passes every chunk of <paramref name="source"/> to <paramref name="action"/>, then writes it to
	/// <paramref name="destination"/> when there is one.
	/// </summary>
	/// <param name="source">The stream to read to its end.</param>
	/// <param name="action">Receives each chunk in order.</param>
	/// <param name="destination">Where each chunk goes once <paramref name="action"/> has seen it, if anywhere.</param>
	internal static void ForEach(Stream source, ChunkAction action, Stream? destination = null)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
		try
		{
			int read;
			while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
			{
				action(buffer.AsSpan(0, read));
				destination?.Write(buffer, 0, read);
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
		}
	}

	/// <summary>
	/// The asynchronous form of <see cref="ForEach"/>: reads with <see cref="Stream.ReadAsync(Memory{byte}, CancellationToken)"/>
	/// and writes with <see cref="Stream.WriteAsync(ReadOnlyMemory{byte}, CancellationToken)"/>, so no thread is held
	/// and a stream that refuses synchronous I/O, such as a Kestrel request body, can be used (issue #172).
	/// </summary>
	/// <param name="source">The stream to read to its end.</param>
	/// <param name="action">Receives each chunk in order, synchronously between reads.</param>
	/// <param name="destination">Where each chunk goes once <paramref name="action"/> has seen it, if anywhere.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that completes once the source has been read to its end.</returns>
	internal static async Task ForEachAsync(Stream source, ChunkAction action, Stream? destination, CancellationToken cancellationToken)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
		try
		{
			int read;
			while ((read = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
			{
				action(buffer.AsSpan(0, read));
				if (destination is not null)
				{
					await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
				}
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
		}
	}
}
