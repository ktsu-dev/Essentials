# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build Commands

```bash
# Restore, build, and test (standard workflow)
dotnet restore
dotnet build
dotnet test

# Run a single test
dotnet test --filter "FullyQualifiedName~TestMethodName"

# Build specific configuration
dotnet build -c Release
```

## Project Structure

This is a .NET library (`ktsu.Essentials`) providing high-performance interfaces and implementations for common cross-cutting concerns: compression, encoding, obfuscation, encryption, hashing, serialization, caching, persistence, validation, logging, navigation, randomness, probability distributions, command execution, and filesystem access. The solution uses:

- **ktsu.Sdk** - Custom SDK providing shared build configuration
- **MSTest.Sdk** - Test project SDK with Microsoft Testing Platform
- Multi-targeting: net10.0, net9.0, net8.0, net7.0, net6.0, netstandard2.1

### Key Files

- `Essentials/ICompressionProvider.cs` - Compression/decompression interface with Span, Stream, and string support
- `Essentials/IEncodingProvider.cs` - Format/transport encoding interface (Base64, Hex)
- `Essentials/IObfuscationProvider.cs` - Reversible obfuscation interface (NOT encryption); implementations compose encoding transforms and simple byte operations
- `Essentials/IEncryptionProvider.cs` - Encryption/decryption interface with key/IV management
- `Essentials/IHashProvider.cs` - Hashing interface with configurable output length
- `Essentials/IIncrementalHash.cs` - Chunk-by-chunk hashing contract; `IHashProvider.CreateIncremental()` returns one
- `Essentials/IncrementalHashAdapter.cs` - Public adapter over `System.Security.Cryptography.IncrementalHash`, shared by the cryptographic hash providers
- `Essentials/BufferingIncrementalHash.cs` - Internal buffering fallback behind the `CreateIncremental()` default body
- `Shared/NonCryptoIncrementalHash.cs` - Adapter over `NonCryptographicHashAlgorithm`, linked into the six `System.IO.Hashing` providers rather than placed in the interfaces-only package
- `Essentials/IKeyedHashProvider.cs` - Keyed hashing (HMAC) interface for authenticating data with a secret key
- `Essentials/FixedTimeComparison.cs` - Static fixed-time byte comparison for tags obtained outside `IKeyedHashProvider.Verify`
- `Shared/HmacKeyedHashCore.cs` - HMAC implementation shared across algorithms, linked into the three keyed hash provider projects rather than placed in the interfaces package
- `Essentials/IRandomProvider.cs` - Uniform randomness interface. `NextBytes(Span<byte>)` is the only required member; the integer, floating-point, shuffle, choice and sampling members are default implementations over it. Deliberately has no async tier
- `Essentials/RandomHelpers.cs` - Internal helpers behind those defaults: unbiased bounded draws (Lemire for 32 bits, rejection for 64), finite/probability/weight validation
- `Essentials/IDistribution.cs` - `IDistribution<T>`, the shared contract of a univariate distribution: moments, support, CDF, survival function, quantile, median and sampling
- `Essentials/IContinuousDistribution.cs` - `IDistribution<double>` plus `Pdf`/`LogPdf`
- `Essentials/IDiscreteDistribution.cs` - `IDistribution<int>` plus `Pmf`/`LogPmf`, and a default `Quantile` that bisects the CDF. That default is an explicit reimplementation of `IDistribution<int>.Quantile`, which CA1033 misreads as an explicit implementation on a class; the suppression on it says why
- `Shared/DeflateBound.cs` - zlib's `deflateBound` plus container overhead, linked into the Deflate, Gzip and ZLib providers as their `GetMaxCompressedLength`
- `Shared/BoundedDecompression.cs` - The span overload of `TryDecompress` for Deflate, Gzip and ZLib: reads the decompressing stream straight into the destination and fails once it is full and more output remains, so the destination bounds the work. See issue #122. Brotli uses `BrotliDecoder` directly instead, which reports a truncated stream itself, and how much input the stream took, so bytes after its end fail on every path (issue #178). It decompresses from a pooled copy when the source overlaps the destination, because the decoder flushes its 4 MiB window into the destination before it has read all its input (issue #185)
- `Shared/CompressedStreamEnd.cs` - Gzip's CRC-32 and length trailer and ZLib's Adler-32, checked against the output on every decompression path, because `GZipStream` and `ZLibStream` treat input that runs out as a clean end of stream. A Gzip trailer shorter than the whole output is a later member's, and is accepted only when its CRC-32 matches that much output from the end (issue #171). A last member that holds nothing has a zero trailer, accepted only when the input ends in the whole 20-byte empty member (issue #186). Raw Deflate has no trailer, so its truncation cannot be detected. See issue #80
- `Shared/StreamChunks.cs` - Reads a stream a chunk at a time through a pooled buffer, linked into the FNV hash and the Xor, Caesar and BitRotate obfuscation providers, whose stream paths otherwise made a call per byte. See issue #91. `ForEachAsync` is the same loop over `ReadAsync`/`WriteAsync`, which those three obfuscators' async stream paths use (#172)
- `Shared/SpecialFunctions.cs` - Incomplete gamma, incomplete beta, error function, normal quantile and cancellation-free `ExpM1`/`Log1P`, linked into the Normal, LogNormal, Exponential, Binomial, Poisson and Geometric providers rather than placed in the interfaces-only package
- `Shared/DistributionArguments.cs` - Parameter validation shared by every distribution provider, linked in the same way
- `Shared/ProviderRegistration.cs` - DI registration for providers whose `Add…Provider` overloads take arguments (Xor, Caesar, BitRotate and every distribution): a call replaces an earlier registration of the same concrete type in place, and `AddEssentials()` keeps a registration made before it, whether as the concrete type, the interface or both, moved to its default's position, rather than overwriting it; a concrete-only one gains an interface registration forwarding to it. Linked into those providers and `Essentials.All`. See issues #132 and #156
- `Shared/FileRecordStore.cs` - Everything the FileSystem and Temp persistence providers do, which differ only in where their directory is; linked into both, and ConfigHome and DataHome delegate to FileSystem. Cancellation passes through as itself, every other failure is a `PersistenceProviderException`. A record that is there but deserializes to null throws rather than reading as missing, so `RetrieveOrCreateAsync` never writes a default over a file it could not parse (#82). A non-nullable value type is read as `Nullable<T>`, so a failed parse is null there too while a stored `0` still reads back (#200). `RetrieveOrCreateAsync` publishes its new instance only if nothing has appeared meanwhile (#144); `ClearAsync` also removes staging files older than a minute, which an interrupted write left behind (#145)
- `Shared/AtomicFile.cs` - The file operations under it: each store stages its data in a uniquely named `<guid>.tmp` beside the target and publishes it with an overwriting move, so concurrent writers can't collide and a reader never sees the key missing; reads and deletes retry the sharing violation a reader or a replace in progress raises (#143). `TryCreateAsync` opens the target with `FileMode.CreateNew` rather than staging and moving, because a non-overwriting `File.Move` is a check then a rename on Unix and loses a record published in between. Off Windows, .NET emulates `FileShare.None` with an advisory lock whose refusal carries a raw `EWOULDBLOCK` (11 on Linux, 35 on macOS) as its `HResult`, which counts as a sharing violation there
- `Essentials/ISerializationProvider.cs` - Object serialization/deserialization interface
- `Shared/Utf8Bom.cs` - Strips a leading UTF-8 byte order mark, linked into the four serialization providers so each byte `Deserialize` overload reads `File.ReadAllBytes` output from Notepad or Visual Studio the same way its text overloads do
- `Essentials/ISerializationOptions.cs` - Configurable serialization options (naming, inclusion, boxing policies)
- `Essentials/ICacheProvider.cs` - Generic cache interface with expiration and get-or-add
- `Essentials/IPersistenceProvider.cs` - Object persistence interface with pluggable backends
- `Essentials/IValidationProvider.cs` - Validation interface with structured results
- `Essentials/ILoggingProvider.cs` - Logging interface with six severity levels
- `Essentials/UserDirectories.cs` - Public XDG base directory helpers: data, config, state and cache homes, each with an application-directory variant. The persistence providers use the first two
- `Essentials/INavigationProvider.cs` - Browser-like back/forward navigation interface
- `Essentials/ICommandExecutor.cs` - Shell command execution interface; `Execute(command, environmentVariables, workingDirectory, cancellationToken)` is the synchronous primitive that every other synchronous member composes over
- `Essentials/IFileSystemProvider.cs` - Filesystem abstraction extending Testably.Abstractions
- `Essentials/ProviderHelpers.cs` - Internal utilities for async wrapping, stream bridging, UTF8 transforms
- `Essentials/PersistenceProviderUtilities.cs` - Shared utilities for persistence providers (safe filenames, culture-independent key formatting via `FormatKey`, and key conversion back from a filename). Reserved characters are written as `%XX`, and an unpaired surrogate as `%uXXXX`, because Unix file systems would otherwise store it as U+FFFD (#202)
- `Essentials/PersistenceProviderException.cs` - Custom exception for persistence operations

### Provider Implementations (in solution)

Each provider implementation ships as its own project/package named `Essentials.<Category>.<Impl>` (NuGet id `ktsu.Essentials.<Category>.<Impl>`):

- **CompressionProviders**: Gzip, Brotli, Deflate, ZLib (ZLib targets net6.0+ only, not netstandard2.1)
- **EncodingProviders**: Base64, Hex
- **ObfuscationProviders**: Xor, Caesar, Reverse, BitRotate, Base64, Hex, Composite
- **EncryptionProviders**: Aes
- **HashProviders**: MD5, SHA1, SHA256, SHA384, SHA512, FNV1_32, FNV1a_32, FNV1_64, FNV1a_64, CRC32, CRC64, XxHash32, XxHash64, XxHash3, XxHash128
- **KeyedHashProviders**: HmacSha256, HmacSha384, HmacSha512
- **RandomProviders**: Native (System.Random), Crypto (RandomNumberGenerator), Xoshiro (xoshiro256**), Pcg (PCG-XSH-RR). Xoshiro and Pcg write the algorithm out, so a seed replays identically across platforms and framework versions, which `System.Random` does not promise. The three stateful providers register as transients because they are not thread-safe; Crypto is stateless and registers as a singleton
- **DistributionProviders**: Uniform, Normal, Exponential, LogNormal, Triangular (continuous); Bernoulli, Binomial, Poisson, Geometric, Categorical (discrete). Triangular, Binomial and Categorical need parameters with no standard default and are excluded from `AddEssentials()`, like the composite obfuscator
- **SerializationProviders**: Json (System.Text.Json; takes a `JsonSerializerOptions`, copied, or defaults to indented output), NewtonsoftJson, Yaml, Toml
- **FileSystemProviders**: Native, InMemory (Testably.Abstractions.Testing's `MockFileSystem`; excluded from `AddEssentials()` because resolving one `IFileSystemProvider` returns the last registered, and an app that silently wrote to memory would lose its data)
- **CommandExecutors**: Native
- **LoggingProviders**: Console, File (rolling, one line per entry, through `IFileSystemProvider`; excluded from `AddEssentials()` because it needs a directory). See [The file logger](#the-file-logger)
- **CacheProviders**: InMemory
- **NavigationProviders**: InMemory
- **PersistenceProviders**: DataHome, ConfigHome, FileSystem, InMemory, Temp (DataHome and ConfigHome resolve XDG paths — `$XDG_DATA_HOME` else `~/.local/share/<app>`, `$XDG_CONFIG_HOME` else `~/.config/<app>` — with the same layout on every platform; `~` is `%USERPROFILE%` on Windows. Both delegate storage to `FileSystemPersistenceProvider`.)

The **`Essentials.All`** project (`ktsu.Essentials.All`) is a meta-package that references every provider implementation for a one-install "batteries-included" experience; consumers can otherwise cherry-pick individual provider packages.

### Namespace & Naming Convention

Interfaces are defined in the `ktsu.Essentials` namespace (in the `Essentials/` directory). Each provider implementation lives in its own directory `Essentials.<Category>.<Impl>/`, in namespace `ktsu.Essentials.<Category>.<Impl>`, with the class named `<Impl><Category-singular>Provider`. For example, the SHA-256 hash provider is class `SHA256HashProvider` in namespace `ktsu.Essentials.HashProviders.SHA256`, and the XOR obfuscator is class `XorObfuscationProvider` in `ktsu.Essentials.ObfuscationProviders.Xor`. Higher-level concerns compose primitives rather than duplicating them: configuration is an `IPersistenceProvider<TKey>` over a serializer, and each obfuscator composes an encoding transform or a simple reversible byte operation. Obfuscators that wrap an `IEncodingProvider` (Base64, Hex) keep both a parameterless and an encoder-accepting constructor public and are registered via a DI factory lambda to avoid greedy-constructor selection.

### Dependencies

- **Testably.Abstractions** - Base `IFileSystem` interface for filesystem abstraction
- **Polyfill** - Backports of newer .NET APIs for older target frameworks
- **Microsoft.SourceLink.GitHub / AzureRepos.Git** - Source link support for debugging

## Architecture

All provider interfaces follow a consistent three-tier pattern:

1. **Core Try\* methods**: Buffer-based methods over `Span<byte>` or `Stream`. Span overloads are `bool TryX(source, destination, out int bytesWritten)`, paired with a `GetMax…Length` bound per category so callers can size buffers. These are the only methods implementers must provide.
2. **Convenience methods**: Self-allocating methods that call Try\* methods and manage buffers automatically. Provided via default interface implementations.
3. **Async variants**: Task-based async versions with `CancellationToken` support. The stream paths of the compression providers, of `AesEncryptionProvider`, of both encoding providers and of every obfuscation provider, along with `IHashProvider.TryHashAsync(Stream, ...)` and `IKeyedHashProvider.TryHashAsync(ReadOnlyMemory<byte>, Stream, ...)`, are genuinely asynchronous — real `ReadAsync`/`WriteAsync`, no thread held. The rest — serialization, and everything operating on buffers already in memory — are still `Task.Run` wrappers over synchronous work via `ProviderHelpers.RunAsync()`; see issue #8.

   The two encoding providers each mirror their own synchronous memory profile rather than sharing one shape. `HexEncodingProvider` transforms a chunk at a time, because hex maps one byte to two and a chunk boundary never splits a pair; its decoder tops each read up to an even length first, since a `ReadAsync` may legally return fewer bytes than asked for and treating that as end-of-stream would truncate. `Base64EncodingProvider` buffers the whole input, because Base64 maps three bytes to four and a chunked transform would have to carry a partial group across every boundary — which is what its synchronous path does too. A provider makes its stream paths genuine by declaring the two `Try…Async(Stream, Stream, ...)` primitives itself, which replaces the default implementation; the four derived stream defaults compose over those primitives, so overriding two members converts all six. Span-destination async overloads do not exist — an `out` parameter cannot cross an async boundary.

`IRandomProvider` and the distribution interfaces have **no async tier at all**, and that is a decision
rather than an omission. The other interfaces offer async variants because they front I/O; a draw from a
generator or an evaluation of a CDF is a handful of arithmetic instructions over in-memory state, so a
`Task.Run` wrapper would cost orders of magnitude more than the work it wraps. Do not add one.

Where a distribution's tail is small, `SurvivalFunction` is **declared rather than inherited**. The default
subtracts the CDF from one, which discards the tail to cancellation: the normal survival function at 8
sigma is 6.2e-16, and `1 - 0.9999999999999994` keeps about one digit of it. All ten
providers compute the tail directly, and the tests assert the difference.

`StandardDeviation` is declared the same way wherever the variance squares a quantity (Uniform,
Exponential, Triangular, Geometric). The default `Math.Sqrt(Variance)` turns a square that overflows
or underflows into a standard deviation of infinity or zero, though the true value is an ordinary
double (issue #195).

`ICommandExecutor` is the one interface with the mirror-image concern: synchronous methods layered over an
asynchronous one. It declares a synchronous primitive, `Execute(string, IReadOnlyDictionary<string, string>?,
string?, CancellationToken)`, that the other two synchronous members compose over. Its default body bridges to
`ExecuteAsync` with `GetAwaiter().GetResult()` — not `.Result`, which wraps the failure in an
`AggregateException` — and still blocks a thread for the child process's lifetime. `NativeCommandExecutor`
declares the primitive itself and drives `System.Diagnostics.Process` synchronously (a `WaitForExit(timeout)`
poll that honours the cancellation token, with a dedicated thread per redirected stream reading it to the end),
so no pool thread is held; declaring that one member converts all three synchronous overloads. See issue #17.
The reader threads read raw rather than going through the line-splitting `OutputDataReceived` callbacks, so the
synchronous path returns byte-for-byte what the child wrote — the same text `ExecuteAsync` returns — instead of
rewriting the terminators and adding one of its own. See issue #23.
On Unix the command reaches `/bin/sh -c` as one argument, byte for byte: through `ProcessStartInfo.ArgumentList` on
netcoreapp2.1+, and through the MSVCRT-correct `QuoteArgument` on netstandard2.1, which has no `ArgumentList`. See issue #54.

Common patterns are centralized in `ProviderHelpers.cs`:

- `RunAsync()` - Wraps sync methods in `Task.Run` with cancellation. Used by the in-memory async variants and by any stream path whose provider has not declared its own asynchronous primitives.
- `ExecuteToByteArray()` - Calls a try-operation with a MemoryStream destination
- `SpanToStreamBridge()` - Bridges Span input to Stream-based operations
- `Utf8Transform()` - Applies byte operations to UTF8 strings

### The file logger

`FileLoggingProvider` opens, appends to and closes the file for each entry rather than holding it open. That
costs a little per entry and buys three things: another program can read or delete the log while the app
runs, nothing needs disposing, and an I/O failure on one entry cannot leave a broken handle for the next.
Failures (`IOException`, `UnauthorizedAccessException`) are swallowed and counted in `DroppedEntryCount`,
because a logger that throws when the disk fills turns a warning into a crash. Entries are serialized by a
lock within one instance; rolling is not coordinated across processes.

Every entry is one line: the message and exception text escape `\`, `\r`, `\n`, U+0085, U+2028 and U+2029.
Write those escapes in C# source as `'\u2028'`, never as the literal character: a raw U+2028 in source ends
the line, including inside a `///` comment, which is how the doc comment broke while this was written.

Rolling happens before an entry that would push a non-empty file past `MaxFileSizeBytes`, so no file exceeds
the limit unless a single entry does, and such an entry is written whole to a fresh file. `MaxFileCount`
counts the current file, so 1 means a full file is deleted and started again. A roll is all or nothing: the active file and every rolled one move under unique `.rolling`
staging names or up a slot, each move recorded and undone in reverse if a later one is refused, and the
oldest is deleted only after the roll is complete. A refused roll (a viewer holding the file without
`FileShare.Delete` on Windows) appends the entry past the limit rather than dropping it. See issue #120.

### New packages and the validation baseline

`Directory.Build.targets` names a `PackageValidationBaselineVersion` for every project, and a package that
has never shipped has no such version on nuget.org, so its restore fails with `NU1101`. A new provider
project sets `DisablePackageBaselineValidation` in its own csproj, with a comment, and drops it once the
baseline version moves past its first release. `Essentials.FileSystemProviders.InMemory` and
`Essentials.LoggingProviders.File` carry it today.

### Multi-Framework Considerations

The codebase uses `[SuppressMessage]` attributes for APIs not available in netstandard2.1 (e.g., CA1510 for `ArgumentNullException` throw helpers). The `Polyfill` package backports newer APIs where possible. When adding new code, verify availability in netstandard2.1 and use `#if` directives if needed.

## Testing

Tests use **MSTest.Sdk** targeting net10.0 only. The test project (`Essentials.Tests/`) references all provider implementations and tests them through the interface contracts. Key test files:

- `HashProviderTests.cs` - Tests all 15 hash provider implementations
- `IncrementalHashTests.cs` - Tests `CreateIncremental()` and async stream hashing across all 15 hash providers, asserting incremental output equals one-shot output
- `KeyedHashProviderTests.cs` - Tests all 3 HMAC keyed hash providers, `Verify`, and `FixedTimeComparison`
- `RandomProviderTests.cs` - Contract tests over all 4 random providers (bounds, validation, shuffle and sampling invariants, uniformity of a range that does not divide 2^32), plus reference sequences for Xoshiro and Pcg produced by an independent transcription of each published algorithm. Those vectors make a seeded sequence part of the package contract: changing one is a breaking change and this is where it surfaces
- `DistributionProviderTests.cs` - Tests all 10 distributions three ways: contract properties every distribution must have (CDF bounded and non-decreasing, quantile inverts it, density integrates to one, masses sum to one, survival function complements the CDF), reference values computed outside the codebase, and empirical checks that seeded samples match the analytic moments and deciles
- `CacheProviderTests.cs` - Tests cache operations including expiration, and that a legitimately cached `null` is honoured rather than treated as a miss: `Get`/`GetAsync` return it instead of throwing, and `GetOrAdd`/`GetOrAddAsync` return it without re-invoking the factory. `TryGet`'s `bool` is the sole authority on presence — a null check on the value is not a proxy for it. It also pins that an expired entry's removal leaves a value set concurrently under the same key in place (a key type that runs the `Set` between `TryGet`'s read and its remove makes that interleaving deterministic), and that a `TimeSpan.MaxValue` or `TimeSpan.MinValue` time-to-live saturates rather than overflowing
- `AsyncDefaultTests.cs` - The derived async defaults of `IValidationProvider` (`IsValidAsync`, `ValidateAndThrowAsync`) and `ICacheProvider` (`GetAsync`, `GetOrAddAsync`), run against doubles that override only the async primitive and throw from the sync one, so each default is shown to be built on `ValidateAsync`, `TryGetAsync` and `SetAsync` (issue #196)
- `CommandExecutorTests.cs` - Tests command execution, including the synchronous path, cancellation before and during a run (and that both paths kill a cancelled command rather than leaving it to finish, issue #53), a working directory that does not exist, that the synchronous and asynchronous paths capture the same bytes for a command whose output ends without a terminator, and that `ExecuteAndGetOutput` throws unwrapped. `ICommandExecutor`'s own synchronous defaults are reached through a test double that declares only the asynchronous members, since `NativeCommandExecutor` replaces them
- `EncodingProviderTests.cs` - Tests Base64 and Hex encoding
- `ObfuscationProviderTests.cs` - Tests all obfuscation providers via round-trip (obfuscate → deobfuscate), and that the Composite runs its stages in order to obfuscate and in reverse to deobfuscate, on the span, stream and async paths, using an order-sensitive `[Base64, Reverse]` pair, since a pipeline run backwards in both directions would still round-trip
- `FileSystemProviderTests.cs` - Tests filesystem operations
- `LoggingProviderTests.cs` - Tests the console logging provider through `AddEssentials()`
- `FileLoggingProviderTests.cs` - Tests the rolling file logger against `InMemoryFileSystemProvider`: line format and escaping, rolling and retention, concurrency, dropped writes, DI
- `InMemoryFileSystemProviderTests.cs` - Isolation from disk and between instances; the shared contract in `FileSystemProviderTests.cs` runs over it too
- `JsonSerializationOptionsTests.cs` - The `JsonSerializerOptions` constructor and DI overload
- `UserDirectoriesTests.cs` - State and cache homes (data and config are covered in `PersistenceProviderTests.cs`)
- `NavigationProviderTests.cs` - Tests navigation stack behavior, including a nullable destination type where null is a legitimate step in the history rather than an unset current destination
- `PersistenceProviderTests.cs` - Tests all persistence backends
- `SerializationProviderTests.cs` - Tests serialization provider implementations
- `RoundTripTests.cs` - Tests compression/encoding/encryption round-trips
- `DiTests.cs` - Tests dependency injection registration

## CI/CD

### Running the ktsu analyzers locally

`ktsu.Sdk.Analyzers` requires a newer Roslyn than some installed SDKs carry. When it does not match,
every build fails with `CSC : error CS9057: Analyzer assembly ... references version '5.9.0.0' of the
compiler, which is newer than the currently running version` — and the analyzers never run, so
`KTSU****` findings are invisible until CI reports them. CI uses SDK 10.0.400, which carries Roslyn
5.9.

Rather than chase the SDK, override the compiler from NuGet. Put this in a file outside the
repository and point MSBuild at it:

```xml
<Project>
  <ItemGroup>
    <PackageReference Include="Microsoft.Net.Compilers.Toolset" VersionOverride="5.9.0" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

```bash
dotnet build Essentials.slnx -p:CustomAfterMicrosoftCommonProps=/path/to/roslyn59.props
```

Note **`After`**, not `Before`: projects here declare their SDK with `<Sdk Name="..." />` elements
rather than the `<Project Sdk="...">` attribute, which `CustomBeforeMicrosoftCommonProps` does not
reach. Keep the file out of the repository so normal builds, CI and packaging are unaffected.

### Two analyzer rules that contradict each other

`KTSU0001` requires a `System.Memory` reference from every project using `Span<T>`/`Memory<T>`, and
the 47 projects targeting netstandard2.1 do. That reference **cannot be added**: NuGet rejects it
during solution restore with `NU1510` — *"This package is automatically available and does not need
to be referenced explicitly. Remove the PackageReference item."* `NoWarn` metadata on the item does
not reach that check, so the two rules cannot both be satisfied. NuGet is the one describing
reality — the framework supplies the package — so `KTSU0001` is suppressed instead, in
`Directory.Build.targets`, scoped to netstandard2.1.

It has to be `Directory.Build.targets`, not `.props`: ktsu.Sdk assigns `NoWarn` outright, and props
is imported before the SDK, so an addition there is silently overwritten. Check with
`dotnet msbuild <proj> -p:TargetFramework=netstandard2.1 -getProperty:NoWarn` if it ever stops
working.

`CA1859` (use concrete types) is likewise wrong for `Essentials.Tests` and is in its `NoWarn`: the
providers are built on default interface implementations, which are only callable through the
interface, so binding a test to the concrete type would change or break what it dispatches to.

Uses `scripts/PSBuild.psm1` PowerShell module for CI pipeline. Version increments are controlled by commit message tags: `[major]`, `[minor]`, `[patch]`, `[pre]`.

## Code Quality

Do not add global suppressions for warnings. Use explicit suppression attributes with justifications when needed, with preprocessor defines only as fallback. Make the smallest, most targeted suppressions possible.
