# Test cases: duration, date, time and bytes literals

A clause names a chapter and section of `docs/guide/lode/` by number, a diagnostic code of chapter 08 or a section of
[the specification internals](../spec-internals.md) (`INT`). Unless a case says otherwise, the reader has the data
profile and defaults. Positions are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-LIT-001 Duration units

- Clause: 02 §8
- Input: `[1d, 1h30min, 250ms, 0.5min, -2s, 0s, 1d2h3min4s5ms]`.
- Expected: Durations of 864000000000, 54000000000, 2500000, 300000000, -20000000, 0 and 937840050000 ticks.

## TC-LIT-002 Duration syntax errors

- Clause: 02 §8; INT Durations; GBLD0113
- Input: `a: 30s1h`, `a: 1h1h`, `a: 1h30`, `a: -1.5m`.
- Expected: GBLD0113 at 1:4 for each, and for `a: 5m`, `a: 1m` and `a: 5s1h`.

## TC-LIT-003 Duration that is not whole ticks

- Clause: 02 §8; GBLD0114
- Input: `a: 0.00001ms`, and `a: 0.0001ms`.
- Expected: The first is GBLD0114 at 1:4. The second is a Duration of 1 tick.

## TC-LIT-004 Duration out of the 64 bit range

- Clause: 04 §4; 08 §3; GBLD0113
- Input: `a: 922337203685.4775807s`, `a: -922337203685.4775808s`, `a: 922337203685.4775808s`, `a: 99999999999d`.
- Expected: The first two are the largest and smallest tick counts. The last two are GBLD0113 at 1:4.

## TC-LIT-005 Date and time literals

- Clause: 02 §9
- Input: `[2026-12-12, 0001-01-01, 9999-12-31, 2024-02-29, 09:30:00, 23:59:59.1234567]`.
- Expected: Four Dates and two Times with these fields; the last time keeps 7 fraction digits.

## TC-LIT-006 Timestamp literals

- Clause: 02 §9; 04 §3
- Input: `[2026-12-12T09:30:00Z, 2026-12-12T09:30:00.500+02:00, 2026-12-12T09:30:00-14:00]`.
- Expected: Timestamps with offsets 0, +02:00 with a fraction of 5000000 ticks, and -14:00.

## TC-LIT-007 Invalid date, time or timestamp form

- Clause: 02 §9; 08 §3; GBLD0115
- Input: `a: 2026-12-12T09:30Z`, `a: 2026-12-12T09:30:00`, `a: 2026-12-12t09:30:00z`, `a: 09:30`,
  `a: 09:30:00.12345678`, `a: 2026-12-12T09:30:00+14:01`, `a: 2026-1-2`.
- Expected: An error at 1:4 for each; GBLD0115 for all.

## TC-LIT-008 Date or time that does not exist

- Clause: 02 §9; 08 §3; GBLD0116
- Input: `a: 2026-02-30`, `a: 2025-02-29`, `a: 2026-13-01`, `a: 0000-01-01`, `a: 24:00:00`, `a: 09:30:60`.
- Expected: GBLD0116 at 1:4 for each.

## TC-LIT-009 Bytes literals

- Clause: 02 §10
- Input: `[b"SGVsbG8=", x"cafe01", x"CAFE01", b"", x""]`.
- Expected: Bytes `Hello`; `CA FE 01` twice; two empty Bytes values.

## TC-LIT-010 Invalid base64

- Clause: 02 §10; GBLD0117
- Input: `a: b"abc"`, `a: b"ab c="`, `a: b"ab=c"`, `a: b"a-b_"`, `a: b"\n"`.
- Expected: GBLD0117 at 1:4 for each.

## TC-LIT-011 Invalid hexadecimal bytes

- Clause: 02 §10; GBLD0118
- Input: `a: x"abc"`, `a: x"zz"`, `a: x"ca fe"`.
- Expected: GBLD0118 at 1:4 for each.
