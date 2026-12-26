// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.ObfuscationProviders.BitRotate;

using ktsu.Essentials;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// An obfuscation provider that rotates the bits of each byte left when obfuscating and right when
/// deobfuscating. This is NOT encryption and provides no confidentiality.
/// </summary>
public class BitRotateObfuscationProvider : IObfuscationProvider
{
	private readonly int _bits;

	/// <summary>Initializes a new instance rotating by 3 bits.</summary>
	public BitRotateObfuscationProvider() : this(3) { }

	/// <summary>Initializes a new instance rotating by the specified number of bits (1–7).</summary>
	/// <param name="bits">The number of bits to rotate; must be between 1 and 7 inclusive.</param>
	public BitRotateObfuscationProvider(int bits)
	{
		if (bits is < 1 or > 7)
		{
			throw new ArgumentOutOfRangeException(nameof(bits), bits, "Rotation must be between 1 and 7 bits.");
		}

		_bits = bits;
	}

	private static byte RotateLeft(byte value, int bits) => (byte)((value << bits) | (value >> (8 - bits)));

	private static byte RotateRight(byte value, int bits) => (byte)((value >> bits) | (value << (8 - bits)));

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

		// Copy first so a destination that overlaps the source is never read after it is written.
		data.CopyTo(destination);
		for (int i = 0; i < data.Length; i++)
		{
			destination[i] = RotateLeft(destination[i], _bits);
		}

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
			StreamChunks.ForEach(
				data,
				chunk =>
				{
					for (int i = 0; i < chunk.Length; i++)
					{
						chunk[i] = RotateLeft(chunk[i], _bits);
					}
				},
				destination);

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
	{
		bytesWritten = 0;

		if (destination.Length < obfuscatedData.Length)
		{
			return false;
		}

		// Copy first so a destination that overlaps the source is never read after it is written.
		obfuscatedData.CopyTo(destination);
		for (int i = 0; i < obfuscatedData.Length; i++)
		{
			destination[i] = RotateRight(destination[i], _bits);
		}

		bytesWritten = obfuscatedData.Length;
		return true;
	}

	/// <inheritdoc/>
	public bool TryDeobfuscate(Stream obfuscatedData, Stream destination)
	{
		if (obfuscatedData is null || destination is null)
		{
			return false;
		}

		try
		{
			StreamChunks.ForEach(
				obfuscatedData,
				chunk =>
				{
					for (int i = 0; i < chunk.Length; i++)
					{
						chunk[i] = RotateRight(chunk[i], _bits);
					}
				},
				destination);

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
	/// <remarks>Reads and writes with <c>ReadAsync</c>/<c>WriteAsync</c>, so no thread is held (issue #172).</remarks>
	public async Task<bool> TryObfuscateAsync(Stream data, Stream destination, CancellationToken cancellationToken = default)
	{
		if (data is null || destination is null)
		{
			return false;
		}

		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			await StreamChunks.ForEachAsync(
				data,
				chunk =>
				{
					for (int i = 0; i < chunk.Length; i++)
					{
						chunk[i] = RotateLeft(chunk[i], _bits);
					}
				},
				destination,
				cancellationToken).ConfigureAwait(false);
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
	/// <remarks>Reads and writes with <c>ReadAsync</c>/<c>WriteAsync</c>, so no thread is held (issue #172).</remarks>
	public async Task<bool> TryDeobfuscateAsync(Stream obfuscatedData, Stream destination, CancellationToken cancellationToken = default)
	{
		if (obfuscatedData is null || destination is null)
		{
			return false;
		}

		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			await StreamChunks.ForEachAsync(
				obfuscatedData,
				chunk =>
				{
					for (int i = 0; i < chunk.Length; i++)
					{
						chunk[i] = RotateRight(chunk[i], _bits);
					}
				},
				destination,
				cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException or NotSupportedException)
		{
			// A stream that cannot be read or written is a failure to report, as the encoder-backed
			// obfuscators already do (issue #86).
			return false;
		}
	}
}
