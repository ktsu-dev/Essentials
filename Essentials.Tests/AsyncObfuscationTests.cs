// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ktsu.Essentials;
using ktsu.Essentials.ObfuscationProviders.Base64;
using ktsu.Essentials.ObfuscationProviders.BitRotate;
using ktsu.Essentials.ObfuscationProviders.Caesar;
using ktsu.Essentials.ObfuscationProviders.Composite;
using ktsu.Essentials.ObfuscationProviders.Hex;
using ktsu.Essentials.ObfuscationProviders.Reverse;
using ktsu.Essentials.ObfuscationProviders.Xor;
using ktsu.Essentials.Tests.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Proves the obfuscators' stream paths are genuinely asynchronous (issue #172): an
/// <see cref="AsyncOnlyStream"/> throws from every synchronous member, as a Kestrel request body does,
/// so a provider that falls back to <c>Stream.Read</c> on a pool thread fails here.
/// </summary>
[TestClass]
public class AsyncObfuscationTests
{
	public static IEnumerable<object[]> AllObfuscationProviders =>
	[
		[new HexObfuscationProvider()],
		[new Base64ObfuscationProvider()],
		// A three-byte key over a payload longer than one chunk, so the key offset has to carry across
		// chunk boundaries that do not fall on a multiple of the key length.
		[new XorObfuscationProvider([0x11, 0x22, 0x33])],
		[new CaesarObfuscationProvider()],
		[new BitRotateObfuscationProvider()],
		[new ReverseObfuscationProvider()],
		[new CompositeObfuscationProvider([new XorObfuscationProvider([0x5A, 0xA5]), new Base64ObfuscationProvider()])],
	];

	/// <summary>
	/// A payload longer than <c>StreamChunks.BufferSize</c> and not a multiple of any key length used above.
	/// </summary>
	private static byte[] Payload()
	{
		byte[] payload = new byte[200_003];
		for (int i = 0; i < payload.Length; i++)
		{
			payload[i] = (byte)(i * 7 % 251);
		}

		return payload;
	}

	[TestMethod]
	[DynamicData(nameof(AllObfuscationProviders))]
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "Deliberately exercises the synchronous path to compare its output against the asynchronous path.")]
	public async Task TryObfuscateAsync_UsesOnlyAsyncMembersAndMatchesTheSynchronousPathAsync(IObfuscationProvider provider)
	{
		byte[] payload = Payload();

		using MemoryStream syncSource = new(payload);
		using MemoryStream syncDestination = new();
		Assert.IsTrue(provider.TryObfuscate(syncSource, syncDestination));

		using AsyncOnlyStream asyncSource = new(payload);
		using AsyncOnlyStream asyncDestination = new();
		Assert.IsTrue(
			await provider.TryObfuscateAsync(asyncSource, asyncDestination, TestContext.CancellationTokenSource.Token).ConfigureAwait(false),
			$"{provider.GetType().Name} failed to obfuscate through asynchronous-only streams");

		CollectionAssert.AreEqual(syncDestination.ToArray(), asyncDestination.ToArray(), $"{provider.GetType().Name} wrote different bytes asynchronously");
	}

	[TestMethod]
	[DynamicData(nameof(AllObfuscationProviders))]
	public async Task TryDeobfuscateAsync_RoundTripsThroughAsyncOnlyStreamsAsync(IObfuscationProvider provider)
	{
		byte[] payload = Payload();
		byte[] obfuscated = provider.Obfuscate(payload);

		using AsyncOnlyStream source = new(obfuscated);
		using AsyncOnlyStream destination = new();
		Assert.IsTrue(
			await provider.TryDeobfuscateAsync(source, destination, TestContext.CancellationTokenSource.Token).ConfigureAwait(false),
			$"{provider.GetType().Name} failed to deobfuscate through asynchronous-only streams");

		CollectionAssert.AreEqual(payload, destination.ToArray(), $"{provider.GetType().Name} did not restore the payload");
	}

	[TestMethod]
	[DynamicData(nameof(AllObfuscationProviders))]
	public async Task DerivedAsyncMembers_UseOnlyAsyncStreamMembersAsync(IObfuscationProvider provider)
	{
		byte[] payload = Payload();
		byte[] expected = provider.Obfuscate(payload);
		CancellationToken token = TestContext.CancellationTokenSource.Token;

		using AsyncOnlyStream source = new(payload);
		CollectionAssert.AreEqual(expected, await provider.ObfuscateAsync(source, token).ConfigureAwait(false), "ObfuscateAsync(Stream)");

		using AsyncOnlyStream fromMemory = new();
		Assert.IsTrue(await provider.TryObfuscateAsync(payload.AsMemory(), fromMemory, token).ConfigureAwait(false), "TryObfuscateAsync(ReadOnlyMemory, Stream)");
		CollectionAssert.AreEqual(expected, fromMemory.ToArray(), "TryObfuscateAsync(ReadOnlyMemory, Stream)");

		using AsyncOnlyStream obfuscated = new(expected);
		CollectionAssert.AreEqual(payload, await provider.DeobfuscateAsync(obfuscated, token).ConfigureAwait(false), "DeobfuscateAsync(Stream)");

		using AsyncOnlyStream restored = new();
		Assert.IsTrue(await provider.TryDeobfuscateAsync(expected.AsMemory(), restored, token).ConfigureAwait(false), "TryDeobfuscateAsync(ReadOnlyMemory, Stream)");
		CollectionAssert.AreEqual(payload, restored.ToArray(), "TryDeobfuscateAsync(ReadOnlyMemory, Stream)");
	}

	[TestMethod]
	[DynamicData(nameof(AllObfuscationProviders))]
	public async Task TryObfuscateAsync_HonoursAnAlreadyCancelledTokenAsync(IObfuscationProvider provider)
	{
		using AsyncOnlyStream source = new([1, 2, 3]);
		using AsyncOnlyStream destination = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);

		bool honoured = false;
		try
		{
			_ = await provider.TryObfuscateAsync(source, destination, cancelled.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			honoured = true;
		}

		Assert.IsTrue(honoured, $"{provider.GetType().Name} must honour an already-cancelled token before any work begins.");
		Assert.IsEmpty(destination.ToArray(), "Nothing should have been written.");
	}

	public TestContext TestContext { get; set; } = null!;
}
