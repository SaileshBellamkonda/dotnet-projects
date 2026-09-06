// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The state of a <see cref="StatefulSecretLineRule"/> for one redaction call: it reads the lines of one text in order, and masks the secrets that the lines before them make recognizable.
/// </summary>
/// <remarks>
/// <para>
/// The redactor makes one scan for each rule at the start of each call and drops it at the end, so a scan is used by one thread at a time and needs no locking. For every line of the text that the redactor scans (a blank line and a line inside a private key block are
/// not scanned), it calls <see cref="Observe"/> once, and then <see cref="Redact"/> for each pass over the line: the redactor repeats the passes until the line stops changing, so <see cref="Redact"/> must not change what the scan remembers, and a line it
/// has already masked must come back unchanged. The rules are shared by every device type and credential domain of a container.
/// </para>
/// <para>
/// A scan can only mask. What <see cref="Redact"/> returns is accepted when it is the line it was given with one or more non-empty spans replaced by <see cref="ConfigRedactor.MASK"/>, or that line itself; a span that holds a whole mask that the line
/// already holds must be that mask, which is then kept (a part of a mask counts as ordinary text). Anything else (text
/// reordered, inserted, deleted or replaced, a mask that replaces nothing, an empty text, <see langword="null"/>, the
/// line as <see cref="Observe"/> saw it before the built-in rules masked it)
/// masks the whole line, so a scan can never bring back what the built-in rules masked. A line of more than 4096 characters is not rewritten: when <see cref="Redact"/> would change it at all, the whole line is masked.
/// </para>
/// <para>
/// A scan must not throw: the redactor catches only the match timeout of a regular expression, which masks the whole line, so any other exception escapes from the redaction and no text is returned.
/// </para>
/// </remarks>
public interface IStatefulSecretLineScan
{
	/// <summary>Reads a line to update what the scan remembers; it is called once for each line, before <see cref="Redact"/>.</summary>
	/// <param name="line">The line as the device printed it, without its terminator.</param>
	/// <param name="indent">The number of white-space characters the line starts with.</param>
	void Observe(string line, int indent);

	/// <summary>Masks the secret that the line holds, if the lines before it make one recognizable.</summary>
	/// <param name="line">The line as the built-in rules and the rules before this one left it, without its terminator: a secret that a built-in rule masked is no longer in it.</param>
	/// <param name="indent">The number of white-space characters the line the pass started from starts with.</param>
	/// <returns><paramref name="line"/> with one or more non-empty spans replaced by <see cref="ConfigRedactor.MASK"/>, or <paramref name="line"/> itself when the scan masks nothing. Any other result masks the whole line.</returns>
	string Redact(string line, int indent);
}
