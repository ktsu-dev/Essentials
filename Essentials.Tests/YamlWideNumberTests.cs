// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.Tests;

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using ktsu.Essentials;
using ktsu.Essentials.SerializationProviders.Yaml;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// YamlDotNet has no converter for <c>BigInteger</c>, <c>Half</c>, <c>Int128</c> or <c>UInt128</c>, so it wrote their public properties, which read back as zero while the serialize reported success (issue #219).
/// </summary>
[TestClass]
public sealed class YamlWideNumberTests
{
	[TestMethod]
	public void Yaml_Round_Trips_Wide_Numbers_As_Scalars()
	{
		// YamlDotNet has no scalar converter for Half, Int128, UInt128 or BigInteger, so it wrote their public
		// properties ({} or isZero/sign), which read back as zero while the serialize reported success (issue #219).
		ISerializationProvider serializer = new YamlSerializationProvider();
		BigInteger big = BigInteger.Parse("123456789012345678901234567890", CultureInfo.InvariantCulture);
		WideNumbers original = new()
		{
			Big = big,
			NegativeBig = -big * big,
			Bigs = [big, BigInteger.MinusOne],
			OptionalBig = big,
#if NET5_0_OR_GREATER
			Small = (Half)1.5,
			Smalls = [(Half)2.5, Half.MaxValue],
			OptionalSmall = (Half)0.1,
#endif
#if NET7_0_OR_GREATER
			Id128 = Int128.MinValue,
			Counter128 = UInt128.MaxValue,
			Ids128 = [Int128.MaxValue, Int128.One],
			Counters128 = [UInt128.MaxValue],
#endif
		};

		using StringWriter writer = new();
		Assert.IsTrue(serializer.TrySerialize(original, writer));
		string text = writer.ToString();
		WideNumbers? back = serializer.Deserialize<WideNumbers>(text);

		Assert.IsNotNull(back, $"YAML could not read back what it wrote:\n{text}");
		Assert.IsFalse(text.Contains("isZero", StringComparison.Ordinal), $"YAML wrote a BigInteger's properties:\n{text}");
		Assert.IsFalse(text.Contains("{}", StringComparison.Ordinal), $"YAML wrote a number as an empty map:\n{text}");
		Assert.AreEqual(original.Big, back.Big, $"YAML lost a BigInteger:\n{text}");
		Assert.AreEqual(original.NegativeBig, back.NegativeBig, $"YAML lost a negative BigInteger:\n{text}");
		CollectionAssert.AreEqual(original.Bigs, back.Bigs, $"YAML lost a BigInteger list:\n{text}");
		Assert.AreEqual(original.OptionalBig, back.OptionalBig, $"YAML lost a nullable BigInteger:\n{text}");
		Assert.IsNull(back.MissingBig, $"YAML invented a nullable BigInteger:\n{text}");
#if NET5_0_OR_GREATER
		Assert.AreEqual(original.Small, back.Small, $"YAML lost a Half:\n{text}");
		CollectionAssert.AreEqual(original.Smalls, back.Smalls, $"YAML lost a Half list:\n{text}");
		Assert.AreEqual(original.OptionalSmall, back.OptionalSmall, $"YAML lost a nullable Half:\n{text}");
#endif
#if NET7_0_OR_GREATER
		Assert.AreEqual(original.Id128, back.Id128, $"YAML lost an Int128:\n{text}");
		Assert.AreEqual(original.Counter128, back.Counter128, $"YAML lost a UInt128:\n{text}");
		CollectionAssert.AreEqual(original.Ids128, back.Ids128, $"YAML lost an Int128 list:\n{text}");
		CollectionAssert.AreEqual(original.Counters128, back.Counters128, $"YAML lost a UInt128 list:\n{text}");
#endif
	}

	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "A settable collection is what a settings class written for a serializer usually has, and not every serializer here fills a read-only one.")]
	public sealed class WideNumbers
	{
		public BigInteger Big { get; set; }

		public BigInteger NegativeBig { get; set; }

		public Collection<BigInteger> Bigs { get; set; } = [];

		public BigInteger? OptionalBig { get; set; }

		public BigInteger? MissingBig { get; set; }
#if NET5_0_OR_GREATER

		public Half Small { get; set; }

		public Collection<Half> Smalls { get; set; } = [];

		public Half? OptionalSmall { get; set; }
#endif
#if NET7_0_OR_GREATER

		public Int128 Id128 { get; set; }

		public UInt128 Counter128 { get; set; }

		public Collection<Int128> Ids128 { get; set; } = [];

		public Collection<UInt128> Counters128 { get; set; } = [];
#endif
	}
}
