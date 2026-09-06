// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// A rule that masks a secret whose line cannot be recognized on its own, because what it means depends on the lines that came before it in the same text (a block that an earlier line opened, for instance).
/// </summary>
/// <param name="Name">
/// The name of the rule: one to 64 letters, digits, dots, hyphens or underscores, compared ignoring case. It is what identifies the rule, so a verb of a package that creates the rule again for each credential domain adds it once.
/// </param>
/// <param name="Begin">
/// Creates the state of one redaction call. It is called once at the start of every call and returns a new object each time, so that what a rule remembers while it reads one text never reaches the next text; the rule keeps no state of its own
/// outside the object it returns.
/// </param>
/// <remarks>
/// <para>
/// Add the rule with <see cref="ConfigBuilderExtensions.AddStatefulSecretLineRule"/> and take it back with <see cref="ConfigBuilderExtensions.RemoveStatefulSecretLineRule"/>. The redaction of a client calls <see cref="IStatefulSecretLineScan.Observe"/> once for each line it scans, and then
/// <see cref="IStatefulSecretLineScan.Redact"/> for each pass over the line, after the built-in rules and before the
/// line patterns: those of the host (<see cref="NetTillerOptions.SecretLinePatterns"/>) and then the secret-line rules
/// of the container (<see cref="ConfigBuilderExtensions.AddSecretLineRule"/>). What it returns can only mask. Two rules
/// are the same when their names are, whatever their delegates.
/// </para>
/// </remarks>
public sealed record StatefulSecretLineRule(string Name, Func<IStatefulSecretLineScan> Begin);
