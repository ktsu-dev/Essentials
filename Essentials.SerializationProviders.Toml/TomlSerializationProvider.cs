// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.Essentials.SerializationProviders.Toml;

using ktsu.Essentials;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Text;
using Tomlyn;
using Tomlyn.Model;

/// <summary>
/// A serialization provider that uses Tomlyn for serializing and deserializing objects.
/// </summary>
/// <remarks>
/// Both directions go through Tomlyn's model binding with the same options, so a property is written and read
/// under one name: <c>DisplayName</c> becomes <c>display_name</c> on the way out and is matched by it on the way
/// back, and lists and nested objects round trip. Keys with no matching property are ignored. Deserializing
/// needs a class with a public parameterless constructor; any other type, such as a positional record or a
/// struct, deserializes to <see langword="default"/>.
/// </remarks>
public class TomlSerializationProvider : ISerializationProvider
{
	/// <summary>The options both directions bind with, so names and values convert the same way in each.</summary>
	private static readonly TomlModelOptions ModelOptions = new()
	{
		IgnoreMissingProperties = true,
		ConvertToToml = ToTomlValue,
		ConvertToModel = ToModelValue,
	};

	/// <summary>
	/// Writes the scalars TOML has no type for as strings. Tomlyn would otherwise write a <see cref="Guid"/>,
	/// <see cref="decimal"/>, <see cref="TimeSpan"/>, <see cref="Uri"/> or <see cref="Version"/> as an empty
	/// table, which reads back as the default, and throws on a <see cref="char"/>. A decimal is a string rather
	/// than a float so it keeps every digit.
	/// </summary>
	/// <remarks>
	/// A <see cref="DateTimeOffset"/> is a round-trip (<c>"O"</c>) string too. Tomlyn writes an offset
	/// date-time converted to the machine's local offset and to millisecond precision, so the offset and the
	/// ticks below a millisecond would be lost (issue #177). A date-time written by hand is still read by Tomlyn,
	/// which keeps its offset.
	/// <para>
	/// A <see cref="DateTime"/> stays a TOML local date-time, as Tomlyn writes it, but with all seven fractional
	/// digits rather than Tomlyn's default three, so a value such as <see cref="DateTime.UtcNow"/> reads back equal
	/// to itself (issue #214). Tomlyn's read path already restores every digit.
	/// </para>
	/// </remarks>
	private static object? ToTomlValue(object value) => value switch
	{
		IEnumerable sequence when value is not string and not IDictionary && HasStringWrittenItems(value.GetType()) => ToTomlArray(sequence),
		Guid guid => guid.ToString("D", CultureInfo.InvariantCulture),
		decimal number => number.ToString(CultureInfo.InvariantCulture),
		TimeSpan span => span.ToString("c", CultureInfo.InvariantCulture),
		Uri uri => uri.OriginalString,
		char character => character.ToString(),
		Version version => version.ToString(),
		DateTimeOffset moment => moment.ToString("O", CultureInfo.InvariantCulture),
		DateTime moment => new TomlDateTime(new DateTimeOffset(DateTime.SpecifyKind(moment, DateTimeKind.Unspecified), TimeSpan.Zero), 7, TomlDateTimeKind.LocalDateTime),
		_ => ToTomlWideValue(value),
	};

	/// <summary>
	/// Writes the scalars Tomlyn loses or misrepresents for want of a TOML type (issue #218). A
	/// <see cref="BigInteger"/>, <c>Half</c>, <c>Int128</c> or <c>UInt128</c> is an invariant string (<c>"R"</c> for
	/// <c>Half</c>), where Tomlyn wrote an empty table that read back as zero. A <see cref="ulong"/> above
	/// <see cref="long.MaxValue"/> is a string too, since a TOML integer is signed 64-bit and Tomlyn wrapped it to a
	/// negative number; a smaller one stays an integer. A <c>TimeOnly</c> is a TOML local time with all seven
	/// fractional digits rather than Tomlyn's three, as a <see cref="DateTime"/> is.
	/// </summary>
	private static object? ToTomlWideValue(object value) => value switch
	{
		BigInteger number => number.ToString(CultureInfo.InvariantCulture),
		ulong number when number > long.MaxValue => number.ToString(CultureInfo.InvariantCulture),
		ulong number => (long)number,
#if NET5_0_OR_GREATER
		Half number => number.ToString("R", CultureInfo.InvariantCulture),
#endif
#if NET6_0_OR_GREATER
		TimeOnly time => new TomlDateTime(new DateTimeOffset(DateTime.MinValue.Add(time.ToTimeSpan()), TimeSpan.Zero), 7, TomlDateTimeKind.LocalTime),
#endif
#if NET7_0_OR_GREATER
		Int128 number => number.ToString(CultureInfo.InvariantCulture),
		UInt128 number => number.ToString(CultureInfo.InvariantCulture),
#endif
		_ => null,
	};

	/// <summary>
	/// Reports whether <paramref name="type"/> is one of the scalars <see cref="ToTomlWideValue"/> writes, so a list
	/// of them is written item by item too.
	/// </summary>
	private static bool IsWideScalar(Type type)
		=> type == typeof(BigInteger)
		|| type == typeof(ulong)
#if NET5_0_OR_GREATER
		|| type == typeof(Half)
#endif
#if NET6_0_OR_GREATER
		|| type == typeof(TimeOnly)
#endif
#if NET7_0_OR_GREATER
		|| type == typeof(Int128)
		|| type == typeof(UInt128)
#endif
		;

	/// <summary>
	/// Reports whether <paramref name="type"/> is a sequence of one of the scalars <see cref="ToTomlValue"/> converts,
	/// most of which it writes as strings. Tomlyn runs <see cref="TomlModelOptions.ConvertToToml"/> on a list or array as a whole, never on
	/// its items, so without this a <c>List&lt;Guid&gt;</c> would be written as empty tables that read back as
	/// defaults (issue #207). Reading needs nothing extra: Tomlyn runs <see cref="ToModelValue"/> on each item.
	/// <para>
	/// An item that is itself such a sequence counts too, at any depth, so a <c>List&lt;List&lt;Guid&gt;&gt;</c> or a
	/// <c>TimeSpan[][]</c> is written item by item as well (issue #217). <see cref="ToTomlArray"/> sends each inner
	/// sequence back through <see cref="ToTomlValue"/>, which makes it a nested array of converted items.
	/// </para>
	/// </summary>
	private static bool HasStringWrittenItems(Type type)
	{
		foreach (Type candidate in type.GetInterfaces())
		{
			if (candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
			{
				Type item = candidate.GetGenericArguments()[0];
				item = Nullable.GetUnderlyingType(item) ?? item;
				if (IsWideScalar(item))
				{
					return true;
				}

				if (item == typeof(Guid) || item == typeof(decimal) || item == typeof(TimeSpan) || typeof(Uri).IsAssignableFrom(item)
					|| item == typeof(char) || item == typeof(Version) || item == typeof(DateTimeOffset) || item == typeof(DateTime))
				{
					return true;
				}

				if (item != typeof(string) && item != type && typeof(IEnumerable).IsAssignableFrom(item)
					&& !typeof(IDictionary).IsAssignableFrom(item) && HasStringWrittenItems(item))
				{
					return true;
				}
			}
		}

		return false;
	}

	/// <summary>
	/// Writes each item of <paramref name="sequence"/> the way <see cref="ToTomlValue"/> writes it on its own. A TOML
	/// array cannot hold a null, so a null item fails the serialize rather than being dropped.
	/// </summary>
	private static TomlArray ToTomlArray(IEnumerable sequence)
	{
		TomlArray array = [];
		foreach (object? item in sequence)
		{
			array.Add(item is null
				? throw new InvalidOperationException("A TOML array cannot hold a null item.")
				: ToTomlValue(item));
		}

		return array;
	}

	/// <summary>
	/// Reads back the scalars <see cref="ToTomlValue"/> writes as strings, and a decimal written by hand as a
	/// TOML integer or float. Anything else, including a date-time written by hand as a TOML date-time, is left
	/// to Tomlyn.
	/// </summary>
	private static object? ToModelValue(object value, Type targetType)
	{
		Type type = Nullable.GetUnderlyingType(targetType) ?? targetType;
		return value switch
		{
			string text when type == typeof(Guid) => Guid.Parse(text),
			string text when type == typeof(decimal) => decimal.Parse(text, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture),
			string text when type == typeof(TimeSpan) => TimeSpan.ParseExact(text, "c", CultureInfo.InvariantCulture),
			string text when type == typeof(Uri) => new Uri(text, UriKind.RelativeOrAbsolute),
			string { Length: 1 } text when type == typeof(char) => text[0],
			string text when type == typeof(Version) => Version.Parse(text),
			string text when type == typeof(DateTimeOffset) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
			long or double when type == typeof(decimal) => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
			_ => ToWideModelValue(value, type),
		};
	}

	/// <summary>
	/// Reads back the scalars <see cref="ToTomlWideValue"/> writes. A <see cref="ulong"/> written as a TOML integer,
	/// including the negative one an earlier version wrote for a value above <see cref="long.MaxValue"/>, is left to
	/// Tomlyn, which reads it back as the same bits.
	/// </summary>
	private static object? ToWideModelValue(object value, Type type) => value switch
	{
		string text when type == typeof(BigInteger) => BigInteger.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
		long number when type == typeof(BigInteger) => new BigInteger(number),
		string text when type == typeof(ulong) => ulong.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
#if NET5_0_OR_GREATER
		string text when type == typeof(Half) => Half.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
		double number when type == typeof(Half) => (Half)number,
		long number when type == typeof(Half) => (Half)number,
#endif
#if NET6_0_OR_GREATER
		TomlDateTime time when type == typeof(TimeOnly) => TimeOnly.FromTimeSpan(time.DateTime.TimeOfDay),
#endif
#if NET7_0_OR_GREATER
		string text when type == typeof(Int128) => Int128.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
		long number when type == typeof(Int128) => (Int128)number,
		string text when type == typeof(UInt128) => UInt128.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
		long number when type == typeof(UInt128) && number >= 0 => (UInt128)number,
#endif
		_ => null,
	};

	/// <summary>
	/// Gets the conventional file extension for TOML, including the leading dot.
	/// </summary>
	public string FileExtension => ".toml";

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

		// Tomlyn recurses without cycle detection, and the stack overflow a cycle causes cannot be
		// caught, so a self-referencing graph would take the whole process down.
		if (ContainsCycle(obj, new HashSet<object>(ReferenceComparer.Instance), depth: 0))
		{
			return false;
		}

		try
		{
			string toml = Tomlyn.Toml.FromModel(obj, ModelOptions);
			writer.Write(toml);
			return true;
		}
		catch (TomlException)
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
		catch (InvalidOperationException)
		{
			// Tomlyn rejects a value it has no TOML type for this way, as System.Text.Json does
			return false;
		}
		catch (TargetInvocationException)
		{
			// A property getter threw while Tomlyn read it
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

		Func<string, T?>? bind = ModelBinder<T>.Bind;
		if (bind is null)
		{
			return default;
		}

		try
		{
			string content = Encoding.UTF8.GetString(Utf8Bom.Skip(data));
			return bind(content);
		}
		catch (TomlException)
		{
			return default;
		}
		catch (ArgumentException)
		{
			return default;
		}
		catch (InvalidOperationException)
		{
			return default;
		}
		catch (InvalidCastException)
		{
			return default;
		}
		catch (MissingMethodException)
		{
			return default;
		}
	}

	/// <summary>
	/// The deepest nesting <see cref="ContainsCycle"/> follows before treating the graph as
	/// unserializable. It only stops a value type whose properties keep producing new instances of
	/// itself, which Tomlyn would recurse into without end as well.
	/// </summary>
	private const int MaxDepth = 512;

	/// <summary>
	/// Reports whether the graph below <paramref name="value"/> reaches one of its own ancestors,
	/// following the same members Tomlyn's model writer visits: dictionary values, sequence items,
	/// and public readable instance properties that are not indexers or marked
	/// <see cref="IgnoreDataMemberAttribute"/>. An object reached twice along different branches is
	/// not a cycle; only one that appears on its own path is.
	/// </summary>
	private static bool ContainsCycle(object? value, HashSet<object> path, int depth)
	{
		if (value is null || IsScalar(value.GetType()))
		{
			return false;
		}

		if (depth > MaxDepth)
		{
			return true;
		}

		bool tracked = !value.GetType().IsValueType;
		if (tracked && !path.Add(value))
		{
			return true;
		}

		try
		{
			foreach (object? child in Children(value))
			{
				if (ContainsCycle(child, path, depth + 1))
				{
					return true;
				}
			}

			return false;
		}
		finally
		{
			if (tracked)
			{
				path.Remove(value);
			}
		}
	}

	private static IEnumerable<object?> Children(object value)
	{
		if (value is IDictionary dictionary)
		{
			foreach (DictionaryEntry entry in dictionary)
			{
				yield return entry.Value;
			}

			yield break;
		}

		if (value is IEnumerable sequence)
		{
			foreach (object? item in sequence)
			{
				yield return item;
			}

			yield break;
		}

		foreach (PropertyInfo property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			if (!property.CanRead || property.GetIndexParameters().Length != 0 || property.IsDefined(typeof(IgnoreDataMemberAttribute), inherit: true))
			{
				continue;
			}

			object? child;
			try
			{
				child = property.GetValue(value);
			}
			catch (TargetInvocationException)
			{
				// A throwing getter is Tomlyn's to report; it is not a cycle.
				continue;
			}

			yield return child;
		}
	}

	private static bool IsScalar(Type type)
		=> type.IsPrimitive
		|| type.IsEnum
		|| type == typeof(string)
		|| type == typeof(decimal)
		|| type == typeof(DateTime)
		|| type == typeof(DateTimeOffset)
		|| type == typeof(TimeSpan)
		|| type == typeof(Guid)
		|| type == typeof(TomlDateTime);

	/// <summary>Compares by reference, so value-equal objects on a path are not mistaken for a cycle.</summary>
	private sealed class ReferenceComparer : IEqualityComparer<object>
	{
		internal static readonly ReferenceComparer Instance = new();

		public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

		public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
	}

	private static TModel BindModel<TModel>(string content)
		where TModel : class, new()
		=> Tomlyn.Toml.ToModel<TModel>(content, sourcePath: null, ModelOptions);

	/// <summary>
	/// Tomlyn's typed <c>ToModel</c> for <typeparamref name="T"/>, made once per type, or <see langword="null"/>
	/// when <typeparamref name="T"/> is not a class with a public parameterless constructor, which Tomlyn needs to
	/// create it. A delegate rather than a reflected call each time, so a binding failure arrives as itself rather
	/// than wrapped in a <see cref="TargetInvocationException"/>.
	/// </summary>
	private static class ModelBinder<T>
	{
		internal static readonly Func<string, T?>? Bind = Create();

		private static Func<string, T?>? Create()
		{
			Type type = typeof(T);
			if (!type.IsClass || type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null)
			{
				return null;
			}

			MethodInfo method = typeof(TomlSerializationProvider)
				.GetMethod(nameof(BindModel), BindingFlags.NonPublic | BindingFlags.Static)!
				.MakeGenericMethod(type);
#if NET5_0_OR_GREATER
			return method.CreateDelegate<Func<string, T?>>();
#else
			return (Func<string, T?>)method.CreateDelegate(typeof(Func<string, T?>));
#endif
		}
	}
}
