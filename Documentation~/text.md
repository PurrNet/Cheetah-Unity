# Text and numbers in a simulated game

Text your simulated code keeps (a lap's time, a name, a log) is part of the match: the same characters on every
machine, hashed every tick. You write it as you do in C#: `$"..."`, `string.Format`, `ToString("F2")`, `+` and a
`StringBuilder`. This page says how numbers are written, and what is refused.

## Number formats

| Format | Writes | Example |
|---|---|---|
| `F` and decimals | fixed decimals (`F` alone is `F2`) | `3.14159f.ToString("F2")` is `3.14` |
| `N` and decimals | `,` between thousands | `1234567.ToString("N0")` is `1,234,567` |
| `P` and decimals | a percent, with a space | `0.125f.ToString("P1")` is `12.5 %` |
| `D` and digits | a whole number with zeros in front | `7.ToString("D3")` is `007` |
| `X`, `x` and digits | a whole number in hex | `255.ToString("X4")` is `00FF` |
| a pattern of `0`, `#`, `.` and `,` | `0` a digit always, `#` one where the number has it, `,` thousands | `lapTime.ToString("00.000")` is `07.250`; `"#,##0"` |

They work in `ToString`, in `$"{x:F2}"`, in `string.Format`, `StringBuilder.AppendFormat` and `Debug.LogFormat`.

**Rounding is Unity's.** A number is written as Unity's C# writes it: a double's first 15 digits (a float's 7), then
a half rounds away from zero. `0.125f.ToString("F2")` is `0.13`, as in the Editor (a .NET 8 program writes `0.12`).
What rounds to zero has no minus sign: `(-0.001f).ToString("F2")` is `0.00`.

**The point is always `.`**, and thousands are always parted by `,`, on every machine. C# in Unity writes a number in
the machine's language where none is given: in Unity set to German, `0.125.ToString("F2")` is `0,13`. A simulated
game's text is `0.13` everywhere, so that every player's match is the same. Passing
`CultureInfo.InvariantCulture` is allowed and changes nothing.

## What is refused, and what to write

| You write | Why | Write instead |
|---|---|---|
| `price.ToString("C")` | money is written in the machine's country's way | `$"${price:N2}"` |
| `x.ToString("E2")`, `x.ToString("G3")` | the simulation's text has no exponents | `F2`, or a pattern such as `0.###` |
| `x.ToString("0.0 m")`, `x.ToString("0%")` | text or a percent sign inside the pattern | `$"{x:0.0} m"`, `P0` or `$"{x * 100:0}%"` |
| `x.ToString("#;(#)")` | sections for negatives | `x < 0 ? ... : ...` |
| `x.ToString("F12")` of a float | a float has 9 decimals that mean something | `F9` or fewer |
| `x.ToString("N0", new CultureInfo("de-DE"))`, `CultureInfo.CurrentCulture` | another machine would write other text | no culture, or `CultureInfo.InvariantCulture` |

Text you only show (a `Text` or a label set in a `[View]`, or in a `View(...)` from what the text is made of) stays
plain C#, with every format .NET has: `label.text = speed.ToString("E2");` is fine there.
