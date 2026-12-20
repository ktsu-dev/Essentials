// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.Tests;

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using ktsu.Essentials;
using ktsu.Essentials.SerializationProviders.Toml;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Tomlyn wrote <c>Half</c>, <c>Int128</c>, <c>UInt128</c> and <c>BigInteger</c> as empty tables that read back as zero, wrapped a <c>ulong</c> above <c>long.MaxValue</c> to a negative integer, and cut a <c>TimeOnly</c> to milliseconds, while the serialize reported success (issue #218).
/// </summary>
[TestClass]
public sealed class TomlWideScalarTests
{
	[TestMethod]
	public void Toml_Round_Trips_Wide_And_Unsigned_Scalars()
	{
		// Tomlyn wrote Half, Int128, UInt128 and BigInteger as empty tables that read back as zero, wrote a ulong
		// above long.MaxValue as a negative number, and cut a TimeOnly to milliseconds, while the serialize
		// reported success (issue #218).
		ISerializationProvider serializer = new TomlSerializationProvider();
		BigInteger big = BigInteger.Parse("123456789012345678901234567890", CultureInfo.InvariantCulture);
		TomlWideScalars original = new()
		{
			Big = big,
			Bigs = [big, -big],
			Huge = ulong.MaxValue,
			Small = 42,
			Huges = [ulong.MaxValue, 7],
			OptionalHuge = ulong.MaxValue,
#if NET5_0_OR_GREATER
			Half = (Half)1.5,
			Halves = [(Half)2.5],
#endif
#if NET6_0_OR_GREATER
			Time = new TimeOnly(13, 4, 5).Add(TimeSpan.FromTicks(1234567)),
			Times = [new TimeOnly(1, 2, 3).Add(TimeSpan.FromTicks(1234567))],
#endif
#if NET7_0_OR_GREATER
			Id128 = Int128.MaxValue,
			Counter128 = UInt128.MaxValue,
			Ids128 = [Int128.MinValue],
			Counters128 = [UInt128.MaxValue],
#endif
		};

		using StringWriter writer = new();
		Assert.IsTrue(serializer.TrySerialize(original, writer));
		string text = writer.ToString();
		TomlWideScalars? back = serializer.Deserialize<TomlWideScalars>(text);

		Assert.IsNotNull(back, $"TOML could not read back what it wrote:\n{text}");
		foreach (string line in text.Split('\n').Where(l => l.StartsWith("huge", StringComparison.Ordinal) || l.StartsWith("optional_huge", StringComparison.Ordinal)))
		{
			Assert.IsFalse(line.Contains('-', StringComparison.Ordinal), $"TOML wrote an unsigned value as a negative number:\n{text}");
		}

		Assert.AreEqual(original.Big, back.Big, $"TOML lost a BigInteger:\n{text}");
		CollectionAssert.AreEqual(original.Bigs, back.Bigs, $"TOML lost a BigInteger list:\n{text}");
		Assert.AreEqual(original.Huge, back.Huge, $"TOML lost a ulong above long.MaxValue:\n{text}");
		Assert.AreEqual(original.Small, back.Small, $"TOML lost a small ulong:\n{text}");
		CollectionAssert.AreEqual(original.Huges, back.Huges, $"TOML lost a ulong list:\n{text}");
		Assert.AreEqual(original.OptionalHuge, back.OptionalHuge, $"TOML lost a nullable ulong:\n{text}");
#if NET5_0_OR_GREATER
		Assert.AreEqual(original.Half, back.Half, $"TOML lost a Half:\n{text}");
		CollectionAssert.AreEqual(original.Halves, back.Halves, $"TOML lost a Half list:\n{text}");
#endif
#if NET6_0_OR_GREATER
		Assert.AreEqual(original.Time, back.Time, $"TOML lost a TimeOnly's sub-millisecond ticks:\n{text}");
		CollectionAssert.AreEqual(original.Times, back.Times, $"TOML lost a TimeOnly list:\n{text}");
#endif
#if NET7_0_OR_GREATER
		Assert.AreEqual(original.Id128, back.Id128, $"TOML lost an Int128:\n{text}");
		Assert.AreEqual(original.Counter128, back.Counter128, $"TOML lost a UInt128:\n{text}");
		CollectionAssert.AreEqual(original.Ids128, back.Ids128, $"TOML lost an Int128 list:\n{text}");
		CollectionAssert.AreEqual(original.Counters128, back.Counters128, $"TOML lost a UInt128 list:\n{text}");
#endif
	}

	[TestMethod]
	public void Toml_Reads_A_Ulong_Written_As_A_Negative_Integer_By_An_Earlier_Version()
	{
		// Files written before issue #218 hold a ulong above long.MaxValue as its two's-complement long.
		ISerializationProvider serializer = new TomlSerializationProvider();
		TomlWideScalars? back = serializer.Deserialize<TomlWideScalars>("huge = -1\n");
		Assert.AreEqual(ulong.MaxValue, back?.Huge);
	}

	[TestMethod]
	public void Toml_Reads_Hand_Written_Numbers_Into_Wide_Scalars()
	{
		// A TOML file written by hand holds these as plain integers or floats rather than the strings this
		// provider writes, so both forms are read.
		ISerializationProvider serializer = new TomlSerializationProvider();
		string toml = "big = -42\nhuge = 7\n";
#if NET5_0_OR_GREATER
		toml += "half = 2.5\nhalves = [3]\n";
#endif
#if NET7_0_OR_GREATER
		toml += "id128 = -9\ncounter128 = 9\n";
#endif
		TomlWideScalars? back = serializer.Deserialize<TomlWideScalars>(toml);

		Assert.IsNotNull(back);
		Assert.AreEqual(new BigInteger(-42), back.Big);
		Assert.AreEqual(7UL, back.Huge);
#if NET5_0_OR_GREATER
		Assert.AreEqual((Half)2.5, back.Half);
		CollectionAssert.AreEqual(new[] { (Half)3 }, back.Halves.ToArray());
#endif
#if NET7_0_OR_GREATER
		Assert.AreEqual((Int128)(-9), back.Id128);
		Assert.AreEqual((UInt128)9, back.Counter128);
#endif
	}

	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "A settable collection is what a settings class written for a serializer usually has, and not every serializer here fills a read-only one.")]
	public sealed class TomlWideScalars
	{
		public BigInteger Big { get; set; }

		public Collection<BigInteger> Bigs { get; set; } = [];

		public ulong Huge { get; set; }

		public ulong Small { get; set; }

		public Collection<ulong> Huges { get; set; } = [];

		public ulong? OptionalHuge { get; set; }
#if NET5_0_OR_GREATER

		public Half Half { get; set; }

		public Collection<Half> Halves { get; set; } = [];
#endif
#if NET6_0_OR_GREATER

		public TimeOnly Time { get; set; }

		public Collection<TimeOnly> Times { get; set; } = [];
#endif
#if NET7_0_OR_GREATER

		public Int128 Id128 { get; set; }

		public UInt128 Counter128 { get; set; }

		public Collection<Int128> Ids128 { get; set; } = [];

		public Collection<UInt128> Counters128 { get; set; } = [];
#endif
	}
}
