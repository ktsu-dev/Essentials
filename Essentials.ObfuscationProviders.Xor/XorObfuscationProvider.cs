// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.ObfuscationProviders.Xor;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ktsu.Essentials;

/// <summary>
/// An obfuscation provider that XORs each byte with a repeating key. Self-inverse: obfuscation and
/// deobfuscation are the same transform. This is NOT encryption and provides no confidentiality.
/// </summary>
public class XorObfuscationProvider : IObfuscationProvider
{

	private readonly byte[] _key;

	/// <summary>Initializes a new instance with the default single-byte key.</summary>
	public XorObfuscationProvider() : this([0x5A]) { }

	/// <summary>Initializes a new instance with the specified repeating key.</summary>
	/// <param name="key">The non-empty key bytes to XOR against.</param>
	public XorObfuscationProvider(byte[] key)
	{
		Ensure.NotNull(key);
		if (key.Length == 0)
		{
			throw new ArgumentException("Key must contain at least one byte.", nameof(key));
		}

		// Copied so a caller that later zeroes or reuses its array cannot change the transform.
		_key = (byte[])key.Clone();
	}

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
			destination[i] = (byte)(destination[i] ^ _key[i % _key.Length]);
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
			long offset = 0;
			StreamChunks.ForEach(
				data,
				chunk =>
				{
					for (int i = 0; i < chunk.Length; i++)
					{
						chunk[i] ^= _key[(int)((offset + i) % _key.Length)];
					}

					offset += chunk.Length;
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
		=> TryObfuscate(obfuscatedData, destination, out bytesWritten);

	/// <inheritdoc/>
	public bool TryDeobfuscate(Stream obfuscatedData, Stream destination)
		=> TryObfuscate(obfuscatedData, destination);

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
			long offset = 0;
			await StreamChunks.ForEachAsync(
				data,
				chunk =>
				{
					for (int i = 0; i < chunk.Length; i++)
					{
						chunk[i] ^= _key[(int)((offset + i) % _key.Length)];
					}

					offset += chunk.Length;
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
	public Task<bool> TryDeobfuscateAsync(Stream obfuscatedData, Stream destination, CancellationToken cancellationToken = default)
		=> TryObfuscateAsync(obfuscatedData, destination, cancellationToken);
}