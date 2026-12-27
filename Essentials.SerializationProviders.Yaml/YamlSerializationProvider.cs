// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.SerializationProviders.Yaml;

using ktsu.Essentials;
using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Text;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.EventEmitters;
using YamlDotNet.Serialization.NamingConventions;

/// <summary>
/// A serialization provider that uses YamlDotNet for serializing and deserializing objects.
/// </summary>
public class YamlSerializationProvider : ISerializationProvider
{
	/// <summary>
	/// Gets the conventional file extension for YAML, including the leading dot.
	/// </summary>
	public string FileExtension => ".yaml";

	// Unmatched keys are ignored, as the JSON providers do, so a record written before a property was
	// removed or renamed still loads instead of reading back as default.
	private readonly IDeserializer deserializer = WithDateTypeConverters(new DeserializerBuilder())
		.WithNamingConvention(CamelCaseNamingConvention.Instance)
		.IgnoreUnmatchedProperties()
		.WithTypeConverter(WideNumberConverter.Instance)
		.Build();

	// Strings that YAML would read as something else, such as "null", "~" or "true", are quoted, so they
	// read back as the strings they were instead of as null or another type. Strings whose line breaks a
	// block scalar would change are double-quoted; see LineBreakPreservingEmitter.
	private readonly ISerializer serializer = WithDateTypeConverters(new SerializerBuilder())
		.WithNamingConvention(CamelCaseNamingConvention.Instance)
		.WithQuotingNecessaryStrings()
		.WithEventEmitter(next => new LineBreakPreservingEmitter(next))
		.WithTypeConverter(WideNumberConverter.Instance)
		.Build();

	/// <summary>
	/// Writes <see cref="DateTimeOffset"/>, <see cref="System.Version"/>, <c>DateOnly</c> and <c>TimeOnly</c> as
	/// plain invariant scalars and reads them back. YamlDotNet registers no converter for any of them, so it
	/// wrote their public properties, which read back as default while the serialize reported success
	/// (issue #176).
	/// </summary>
	private static TBuilder WithDateTypeConverters<TBuilder>(TBuilder builder)
		where TBuilder : BuilderSkeleton<TBuilder> =>
		builder.WithTypeConverter(TextScalarConverter.Instance);

	/// <summary>
	/// Writes a <see cref="DateTimeOffset"/>, <see cref="System.Version"/>, <c>DateOnly</c> or <c>TimeOnly</c> as one
	/// invariant scalar and parses it back. A <see cref="DateTimeOffset"/> is written round-trip (<c>"O"</c>) and read
	/// with any offset or fraction, as YamlDotNet read it before, so files written by hand still load. A <c>DateOnly</c> is written <c>yyyy-MM-dd</c> and a <c>TimeOnly</c> <c>HH:mm:ss</c> with any
	/// fraction of a second, the forms a person writes by hand, which also read back.
	/// </summary>
	private sealed class TextScalarConverter : IYamlTypeConverter
	{
		internal static readonly TextScalarConverter Instance = new();

		public bool Accepts(Type type)
		{
			Type underlying = Nullable.GetUnderlyingType(type) ?? type;
			return underlying == typeof(DateTimeOffset)
				|| underlying == typeof(System.Version)
#if NET6_0_OR_GREATER
				|| underlying == typeof(DateOnly)
				|| underlying == typeof(TimeOnly)
#endif
				;
		}

		public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
		{
			Scalar scalar = parser.Consume<Scalar>();
			Type target = Nullable.GetUnderlyingType(type) ?? type;
			bool nullable = !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;
			if (nullable && scalar.Style == ScalarStyle.Plain
				&& scalar.Value is "" or "~" or "null" or "Null" or "NULL")
			{
				return null;
			}

			string text = scalar.Value;
			try
			{
#if NET6_0_OR_GREATER
				if (target == typeof(DateOnly))
				{
					return DateOnly.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None);
				}

				if (target == typeof(TimeOnly))
				{
					return TimeOnly.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None);
				}
#endif
				return target == typeof(DateTimeOffset)
					? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
					: System.Version.Parse(text);
			}
			catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
			{
				throw new YamlException(scalar.Start, scalar.End, $"'{text}' is not a valid {target.Name}.", ex);
			}
		}

		public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer)
		{
			string text = value switch
			{
				null => "null",
				DateTimeOffset instant => instant.ToString("O", CultureInfo.InvariantCulture),
#if NET6_0_OR_GREATER
				DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
				TimeOnly time => time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture).TrimEnd('.'),
#endif
				_ => value.ToString() ?? string.Empty,
			};

			emitter.Emit(new Scalar(AnchorName.Empty, TagName.Empty, text, ScalarStyle.Plain, isPlainImplicit: true, isQuotedImplicit: false));
		}
	}

	/// <summary>
	/// Writes a string holding a line break other than <c>\n</c> as a double-quoted scalar. YamlDotNet would
	/// otherwise write it as a block scalar, and YAML reads every line break in a block scalar back as
	/// <c>\n</c>, so <c>\r\n</c>, a lone <c>\r</c>, U+0085, U+2028 and U+2029 were changed while the serialize
	/// reported success (issue #213). A double-quoted scalar escapes them. Every other string keeps its style.
	/// </summary>
	private sealed class LineBreakPreservingEmitter(IEventEmitter nextEmitter) : ChainedEventEmitter(nextEmitter)
	{
		private static readonly char[] AlteredLineBreaks = ['\r', '\u0085', '\u2028', '\u2029'];

		public override void Emit(ScalarEventInfo eventInfo, IEmitter emitter)
		{
			if (eventInfo.Source.Value is string text && text.IndexOfAny(AlteredLineBreaks) >= 0)
			{
				eventInfo.Style = ScalarStyle.DoubleQuoted;
			}

			base.Emit(eventInfo, emitter);
		}
	}

	/// <summary>
	/// Writes <see cref="BigInteger"/>, <c>Half</c>, <c>Int128</c> and <c>UInt128</c> as plain invariant scalars and
	/// reads them back. YamlDotNet has no converter for any of them, so it wrote their public properties instead
	/// (<c>{}</c>, or <c>isZero</c>, <c>sign</c> and the like for a <see cref="BigInteger"/>), which read back as
	/// zero while the serialize reported success (issue #219). A <c>Half</c> is written with <c>"R"</c> so it reads
	/// back to the same value.
	/// </summary>
	private sealed class WideNumberConverter : IYamlTypeConverter
	{
		internal static readonly WideNumberConverter Instance = new();

		public bool Accepts(Type type)
		{
			Type underlying = Nullable.GetUnderlyingType(type) ?? type;
			return underlying == typeof(BigInteger)
#if NET5_0_OR_GREATER
				|| underlying == typeof(Half)
#endif
#if NET7_0_OR_GREATER
				|| underlying == typeof(Int128)
				|| underlying == typeof(UInt128)
#endif
				;
		}

		public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
		{
			Scalar scalar = parser.Consume<Scalar>();
			Type? underlying = Nullable.GetUnderlyingType(type);
			if (underlying is not null && scalar.Style == ScalarStyle.Plain
				&& scalar.Value is "" or "~" or "null" or "Null" or "NULL")
			{
				return null;
			}

			Type target = underlying ?? type;
			string text = scalar.Value;
			try
			{
#if NET5_0_OR_GREATER
				if (target == typeof(Half))
				{
					return Half.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
				}
#endif
#if NET7_0_OR_GREATER
				if (target == typeof(Int128))
				{
					return Int128.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
				}

				if (target == typeof(UInt128))
				{
					return UInt128.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
				}
#endif
				return BigInteger.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
			}
			catch (FormatException ex)
			{
				throw new YamlException(scalar.Start, scalar.End, $"'{text}' is not a valid {target.Name}.", ex);
			}
			catch (OverflowException ex)
			{
				throw new YamlException(scalar.Start, scalar.End, $"'{text}' is out of range for {target.Name}.", ex);
			}
		}

		public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer)
		{
			string text = value switch
			{
				null => "null",
#if NET5_0_OR_GREATER
				Half half => half.ToString("R", CultureInfo.InvariantCulture),
#endif
				IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
				_ => value.ToString() ?? string.Empty,
			};

			emitter.Emit(new Scalar(AnchorName.Empty, TagName.Empty, text, ScalarStyle.Plain, isPlainImplicit: true, isQuotedImplicit: false));
		}
	}

	/// <summary>
	/// Tries to serialize the specified object into the writer.
	/// </summary>
	/// <param name="obj">The object to serialize.</param>
	/// <param name="writer">The writer to write the serialized data to.</param>
	/// <returns>True if the serialization was successful, false otherwise.</returns>
	public bool TrySerialize(object obj, TextWriter writer)
	{
		if (writer is null)
		{
			return false;
		}

		try
		{
			// Serialize into a local buffer and copy it to the caller's writer only on success, so a
			// failure partway through leaves the writer as it was rather than holding half a document.
			using StringWriter buffer = new(CultureInfo.InvariantCulture);
			serializer.Serialize(buffer, obj);
			writer.Write(buffer.ToString());
			return true;
		}
		catch (YamlException)
		{
			return false;
		}
		catch (IOException)
		{
			return false;
		}
		catch (ObjectDisposedException)
		{
			return false;
		}
		catch (TargetInvocationException)
		{
			// A property getter threw while YamlDotNet read it
			return false;
		}
	}

	/// <summary>
	/// Deserializes the specified data into a specific type.
	/// </summary>
	/// <typeparam name="T">The type to deserialize into.</typeparam>
	/// <param name="data">The UTF-8 encoded data to deserialize.</param>
	/// <returns>The deserialized object, or default if deserialization fails.</returns>
	public T? Deserialize<T>(ReadOnlySpan<byte> data)
	{
		if (data.IsEmpty)
		{
			return default;
		}

		try
		{
			string content = Encoding.UTF8.GetString(Utf8Bom.Skip(data));
			return deserializer.Deserialize<T>(content);
		}
		catch (YamlException)
		{
			return default;
		}
		catch (InvalidOperationException)
		{
			return default;
		}
		catch (ArgumentException)
		{
			return default;
		}
	}
}
