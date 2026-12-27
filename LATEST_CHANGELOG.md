## v2.13.0 (minor)

Changes since v2.12.0:

- Move YamlDotNet to 18.1.2 to clear the NU1903 restore failure [patch] (Claude)
- Make the obfuscators' stream paths genuinely async [minor] (Claude)
- Write DateTimeOffset, DateOnly, TimeOnly and Version as YAML scalars [patch] (Claude)
- Test reading hand-written TOML numbers into wide scalars (Claude)
- Move the TOML wide-scalar tests into their own file (Claude)
- Move the YAML wide-number test into its own file (Claude)
- Keep BigInteger, Half, Int128, UInt128, large ulong and TimeOnly ticks in TOML [patch] (Claude)
- Write BigInteger, Half, Int128 and UInt128 as YAML scalars [patch] (Claude)
- Write Guid, decimal and TimeSpan items of nested lists in TOML [patch] (Claude)
- Keep \r, U+0085, U+2028 and U+2029 in YAML strings [patch] (Claude)
- Keep a DateTime's sub-millisecond ticks in TOML [patch] (Claude)

