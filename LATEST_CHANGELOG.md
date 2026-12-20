## v2.12.1 (patch)

Changes since v2.12.0:

- Test reading hand-written TOML numbers into wide scalars (Claude)
- Move the TOML wide-scalar tests into their own file (Claude)
- Move the YAML wide-number test into its own file (Claude)
- Keep BigInteger, Half, Int128, UInt128, large ulong and TimeOnly ticks in TOML [patch] (Claude)
- Write BigInteger, Half, Int128 and UInt128 as YAML scalars [patch] (Claude)
- Write Guid, decimal and TimeSpan items of nested lists in TOML [patch] (Claude)
- Keep \r, U+0085, U+2028 and U+2029 in YAML strings [patch] (Claude)
- Keep a DateTime's sub-millisecond ticks in TOML [patch] (Claude)

