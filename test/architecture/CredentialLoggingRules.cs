// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The credential-logging rule: a library file that registers a named HTTP client also makes a logging choice for it.
/// </summary>
/// <remarks>
/// <para>
/// The default loggers of <c>IHttpClientFactory</c> write header values into the structured state of their records, and the
/// path of the address into their message, so a client that carries a credential must not keep them. A file under <c>src/</c>
/// that calls <c>AddHttpClient</c> with a name (or for a typed client), or registers a Refit client with <c>AddRefitClient</c> or
/// <c>AddRefitGeneratedClient</c>, therefore has to call <c>UseCredentialSafeLogging</c>,
/// which replaces them by the allow-list logger, <c>ApplySafeLoggingOnce</c>, which does the same once for each client name, or
/// <c>RemoveAllLoggers</c>, which writes no record at all. The check is per file: the
/// call that makes the choice may sit on another builder of the same file, as in the registrations that add the client in one
/// method and its logging in another.
/// </para>
/// <para>
/// The parameterless <c>AddHttpClient()</c>, which registers the factory only and no named client, is not a finding. Comments, documentation
/// comments and strings are blanked before the scan, so an example in an XML comment is not a finding either.
/// </para>
/// </remarks>
internal static partial class CredentialLoggingRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "credential logging";

	/// <summary>
	/// The folders that the rule scans, each covering everything below it.
	/// </summary>
	public static readonly ImmutableArray<string> ScannedPaths = ["src"];

	/// <summary>
	/// Scans the files that lie in the scanned folders and ignores the others.
	/// </summary>
	/// <param name="files">The parsed files.</param>
	/// <param name="scannedPaths">The scanned folders.</param>
	/// <returns>One finding per named client registration of a file that makes no logging choice.</returns>
	public static IReadOnlyList<SourceViolation> Scan(IEnumerable<CSharpSourceFile> files, IReadOnlyList<string> scannedPaths)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(scannedPaths);

		return
		[
			.. files
				.Where(file => BannedApiRules.IsScanned(file.RelativePath, scannedPaths))
				.Where(static file => !LoggingChoice().IsMatch(file.Code))
				.SelectMany(static file => NamedClient().Matches(file.Code)
					.Select(match => new SourceViolation(
						file.RelativePath,
						file.LineOf(match.Index),
						RULE,
						"a named HTTP client is registered and the file calls neither UseCredentialSafeLogging nor RemoveAllLoggers: the default factory loggers write header values into their records"))),
		];
	}

	/// <summary>
	/// Matches a call of <c>AddHttpClient</c>, <c>AddRefitClient</c> or <c>AddRefitGeneratedClient</c>, keyed or not, that registers a
	/// named or typed client: it has an argument, or a type argument.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bAdd(?:Keyed)?(?:HttpClient|RefitClient|RefitGeneratedClient)\s*(?:<[^<>]*>\s*\(|\(\s*[^\s)])", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NamedClient();

	/// <summary>
	/// Matches a call that makes the logging choice.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\b(?:UseCredentialSafeLogging|ApplySafeLoggingOnce|RemoveAllLoggers)\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LoggingChoice();
}
