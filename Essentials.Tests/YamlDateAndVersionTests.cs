// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.Tests;

using ktsu.Essentials;
using ktsu.Essentials.SerializationProviders.Yaml;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// YamlDotNet registers no converter for <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c> or <c>Version</c>, so
/// the YAML provider wrote their public properties, which read back as defaults while the serialize reported
/// success (issue #176).
/// </summary>
[TestClass]
public sealed class YamlDateAndVersionTests
{
	[TestMethod]
	public void Yaml_Writes_Dates_And_Versions_As_Scalars()
	{
		ISerializationProvider serializer = new YamlSerializationProvider();
		Dated original = new()
		{
			Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-7)),
			Birthday = new DateOnly(2000, 5, 6),
			Alarm = new TimeOnly(7, 30),
			Schema = new Version(2, 1),
			OptionalBirthday = new DateOnly(1999, 12, 31),
		};

		string text = serializer.Serialize(original);
		Dated? back = serializer.Deserialize<Dated>(text);

		Assert.Contains("created: 2026-01-02T03:04:05.0000000-07:00", text, $"YAML did not write a DateTimeOffset as one scalar:\n{text}");
		Assert.Contains("birthday: 2000-05-06", text, $"YAML did not write a DateOnly as one scalar:\n{text}");
		Assert.Contains("alarm: 07:30:00", text, $"YAML did not write a TimeOnly as one scalar:\n{text}");
		Assert.Contains("schema: 2.1", text, $"YAML did not write a Version as one scalar:\n{text}");
		Assert.IsNotNull(back, $"YAML could not read back what it wrote:\n{text}");
		Assert.AreEqual(original.Created, back.Created, $"YAML lost a DateTimeOffset:\n{text}");
		Assert.AreEqual(original.Created.Offset, back.Created.Offset, $"YAML lost a DateTimeOffset's offset:\n{text}");
		Assert.AreEqual(original.Birthday, back.Birthday, $"YAML lost a DateOnly:\n{text}");
		Assert.AreEqual(original.Alarm, back.Alarm, $"YAML lost a TimeOnly:\n{text}");
		Assert.AreEqual(original.Schema, back.Schema, $"YAML lost a Version:\n{text}");
		Assert.AreEqual(original.OptionalBirthday, back.OptionalBirthday, $"YAML lost a nullable DateOnly:\n{text}");
		Assert.IsNull(back.MissingBirthday, $"YAML invented a nullable DateOnly:\n{text}");
		Assert.IsNull(back.MissingSchema, $"YAML invented a Version:\n{text}");
	}

	[TestMethod]
	public void Yaml_Still_Reads_Hand_Written_Scalars()
	{
		ISerializationProvider serializer = new YamlSerializationProvider();
		const string Text = """
			created: 2024-01-02T03:04:05-07:00
			birthday: 2000-05-06
			alarm: 07:30
			schema: 1.2.3
			missingSchema: null
			""";

		Dated? back = serializer.Deserialize<Dated>(Text);

		Assert.IsNotNull(back, "YAML could not read hand-written scalars");
		Assert.AreEqual(new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(-7)), back.Created);
		Assert.AreEqual(TimeSpan.FromHours(-7), back.Created.Offset);
		Assert.AreEqual(new DateOnly(2000, 5, 6), back.Birthday);
		Assert.AreEqual(new TimeOnly(7, 30), back.Alarm);
		Assert.AreEqual(new Version(1, 2, 3), back.Schema);
		Assert.IsNull(back.MissingSchema);
	}

	public sealed class Dated
	{
		public DateTimeOffset Created { get; set; }

		public DateOnly Birthday { get; set; }

		public TimeOnly Alarm { get; set; }

		public Version? Schema { get; set; }

		public DateOnly? OptionalBirthday { get; set; }

		public DateOnly? MissingBirthday { get; set; }

		public Version? MissingSchema { get; set; }
	}
}
