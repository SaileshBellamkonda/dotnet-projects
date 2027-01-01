// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Removes secrets and invisible characters from text that a build produced.
/// </summary>
/// <remarks>
/// <para>
/// It knows connection-string and <c>name=value</c> secrets, credentials and signatures in URLs, authorization and cookie
/// headers, password and key command-line switches, private key blocks and the common token formats.
/// </para>
/// <para>
/// This is a filter of known shapes, not a guarantee. It does not find a secret that has neither a telling name nor a known
/// format, one that is encoded or split over lines, a switch such as <c>-p secret</c>, a password with a <c>/</c> in a URL,
/// or a private key whose first line is not part of the text.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
public static partial class SecretRedactor
{
	/// <summary>The text that stands where a secret was.</summary>
	public const string MARK = "[redacted]";

	private const int TIMEOUT_MILLISECONDS = 1000;
	private const RegexOptions OPTIONS = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture;

	/// <summary>
	/// Removes escape sequences and control and format characters, then replaces every secret with <see cref="MARK"/>.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The safe text, with line breaks and tabs kept; only <see cref="MARK"/> when checking it took too long.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static string Redact(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		try
		{
			// Invisible characters go first: they could otherwise split a name and hide it.
			string result = Strip(EscapeSequence().Replace(text, ""));
			result = PrivateKey().Replace(result, MARK);
			result = UrlCredentials().Replace(result, "${scheme}" + MARK + "@");
			result = Header().Replace(result, "${name}" + MARK);
			result = AuthorizationScheme().Replace(result, "${name}" + MARK);
			result = QueryValue().Replace(result, "${name}" + MARK);
			result = NamedValue().Replace(result, "${name}" + MARK);
			result = Switch().Replace(result, "${name}" + MARK);
			result = ConfigurationEntry().Replace(result, "${name}" + MARK);
			return KnownToken().Replace(result, MARK);
		}
		catch (RegexMatchTimeoutException)
		{
			// Text that could not be checked is not passed on.
			return MARK;
		}
	}

	private static string Strip(string text)
	{
		StringBuilder kept = new(text.Length);
		foreach (char character in text)
		{
			if (character is '\n' or '\t'
				|| CharUnicodeInfo.GetUnicodeCategory(character) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
			{
				kept.Append(character);
			}
		}

		return kept.ToString();
	}

	[GeneratedRegex(@"\x1B(\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(\x07|\x1B\\)?)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex EscapeSequence();

	[GeneratedRegex(@"-----BEGIN [A-Z ]{0,40}PRIVATE KEY( BLOCK)?-----[\s\S]*?(-----END [A-Z ]{0,40}PRIVATE KEY( BLOCK)?-----|\z)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex PrivateKey();

	[GeneratedRegex(@"(?<scheme>://)[^/\s?#""'<>]+@", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex UrlCredentials();

	// The separator is atomic, so that a second pass cannot give up a space to get past the mark.
	[GeneratedRegex(
		@"(?<name>(?<![\w-])(proxy-authorization|authorization|set-cookie|cookie|x-api-key|api-key|x-nuget-apikey)(?>[""']?[ \t]*[:=][ \t]*[""']?))(?!\[redacted\])[^\r\n""']+",
		OPTIONS,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex Header();

	// A digit or a base64 sign tells a credential from a word, as in "Basic authentication".
	[GeneratedRegex(@"(?<name>\b(bearer|basic)[ \t]+)(?=[a-z._~\-]*[0-9+/=])[a-z0-9._~+/=\-]{8,}", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex AuthorizationScheme();

	[GeneratedRegex(
		@"(?<name>[?&](sig|signature|key|code|auth|sas|x-amz-signature|x-amz-credential|x-amz-security-token)=)[^&\s""'#;]+",
		OPTIONS,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex QueryValue();

	// The name is taken whole and only once per word, which keeps the run time linear.
	[GeneratedRegex(
		@"(?<name>(?<![\w-])(?!publickeytoken)(?=[\w-]*?(password|passwd|pwd|secret|token|api[_-]?key|account[_-]?key|access[_-]?key|private[_-]?key|sharedaccesssignature))(?>[\w-]+)[""']?[ \t]*[:=][ \t]*)(?![""']?\[redacted\])(""[^""\r\n]*""|'[^'\r\n]*'|\{[^}\r\n]*\}|[^;&""'\s][^;&""'\r\n]*)",
		OPTIONS,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex NamedValue();

	[GeneratedRegex(
		@"(?<name>(?<![\w-])--?(password|api-?key|token|secret|client-secret)[ \t]+)(?!\[redacted\])(""[^""\r\n]*""|'[^'\r\n]*'|\S+)",
		OPTIONS,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex Switch();

	[GeneratedRegex(
		@"(?<name>\bkey=""[^""\r\n]{0,100}(password|token|secret|apikey)[^""\r\n]{0,100}""\s+value="")(?!\[redacted\])[^""\r\n]+",
		OPTIONS,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex ConfigurationEntry();

	[GeneratedRegex(
		@"(?<![A-Za-z0-9_-])(gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{22,}|(AKIA|ASIA)[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{35}|npm_[A-Za-z0-9]{36}|oy2[a-z0-9]{43}|xox[abprs]-[A-Za-z0-9-]{10,}|sk-[A-Za-z0-9_-]{20,}|eyJ[A-Za-z0-9_-]+\.eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*)",
		RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex KnownToken();
}
