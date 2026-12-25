// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.ObfuscationProviders.Reverse;

using ktsu.Essentials;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// An obfuscation provider that reverses the byte order. Self-inverse. This is NOT encryption and
/// provides no confidentiality.
/// </summary>
public class ReverseObfuscationProvider : IObfuscationProvider
{
	/// <inheritdoc/>
	public int GetMaxObfuscatedLength(int sourceLength) => sourceLength;

	/// <inheritdoc/>
	public int GetMaxDeobfuscatedLength(int obfuscatedLength) => obfuscatedLength;

	/// <inheritdoc/>
	public bool TryObfuscate(ReadOnlySpan<byte> data, Span<byte> destination, out int bytesWritten)
	{
		bytesWritten = 0;

		if (destination.Length < data.Length)
		{
			return false;
		}

		// CopyTo handles a destination that is, or overlaps, the source; reversing in place afterwards
		// never reads a byte it has already overwritten.
		data.CopyTo(destination);
		destination[..data.Length].Reverse();

		bytesWritten = data.Length;
		return true;
	}

	/// <inheritdoc/>
	public bool TryObfuscate(Stream data, Stream destination)
	{
		if (data is null || destination is null)
		{
			return false;
		}

		try
		{
			using MemoryStream buffer = new();
			data.CopyTo(buffer);
			byte[] bytes = buffer.ToArray();
			Array.Reverse(bytes);
			destination.Write(bytes, 0, bytes.Length);
			return true;
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException or NotSupportedException)
		{
			// A stream that cannot be read or written is a failure to report, as the encoder-backed
			// obfuscators already do (issue #86).
			return false;
		}
	}

	/// <inheritdoc/>
	public bool TryDeobfuscate(ReadOnlySpan<byte> obfuscatedData, Span<byte> destination, out int bytesWritten)
		=> TryObfuscate(obfuscatedData, destination, out bytesWritten);

	/// <inheritdoc/>
	public bool TryDeobfuscate(Stream obfuscatedData, Stream destination)
		=> TryObfuscate(obfuscatedData, destination);

	/// <inheritdoc/>
	/// <remarks>Buffers with <c>CopyToAsync</c> and writes with <c>WriteAsync</c>, so no thread is held (issue #172).</remarks>
	public async Task<bool> TryObfuscateAsync(Stream data, Stream destination, CancellationToken cancellationToken = default)
	{
		if (data is null || destination is null)
		{
			return false;
		}

		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			using MemoryStream buffer = new();
			await data.CopyToAsync(buffer, 81920, cancellationToken).ConfigureAwait(false);
			byte[] bytes = buffer.ToArray();
			Array.Reverse(bytes);
			await destination.WriteAsync(bytes.AsMemory(), cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException or NotSupportedException)
		{
			// A stream that cannot be read or written is a failure to report, as the encoder-backed
			// obfuscators already do (issue #86).
			return false;
		}
	}

	/// <inheritdoc/>
	public Task<bool> TryDeobfuscateAsync(Stream obfuscatedData, Stream destination, CancellationToken cancellationToken = default)
		=> TryObfuscateAsync(obfuscatedData, destination, cancellationToken);
}
