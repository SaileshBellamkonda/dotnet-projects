// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Masks connection secrets (a login password, an enable secret, a private key, a key passphrase) in text, so that a recording, a report or a log made outside the session never holds them.
/// </summary>
/// <remarks>
/// <para>
/// A masker is built once from the literal secrets and does not change afterwards, so one instance can be shared by every thread. It never exposes the values it holds: <see cref="ToString"/> says nothing about them,
/// and no member returns them. The values are copied when the masker is built, so a collection that changes later has no effect on it.
/// </para>
/// <para>
/// <b>The rule is the rule of the session.</b> A masker made with the constructor applies the same rule that keeps secrets out of the text of a session transcript, and the thresholds are fixed: they are not options, because a lower minimum mangles ordinary text and a
/// higher one leaks. A secret of at least eight characters is masked wherever it occurs, because a long secret inside another word is still the secret. A secret of three to seven characters is masked only when it stands alone: if its own edge
/// character is a letter, a digit or an underscore, the characters next to it must not be letters, digits or underscores, so a three-character password does not turn every word that contains it into a mask and does not survive when it is printed
/// on its own. A secret of fewer than three characters is not masked at all. Overlapping and adjacent occurrences are masked as one run, and the mask is always <see cref="MASK"/>, so the text does not tell how long the secret was. The text may span
/// lines, and a secret that holds a line break is found as it is and with each line end (a line feed, a carriage return or both). <see cref="ForCredentialDomain"/> makes a masker that masks more, for results and failures.
/// </para>
/// <para>
/// <b>Text that arrives in pieces.</b> The text of a device arrives read by read, and a read ends where the device chose to end it, so a secret can be cut in two. <see cref="OpenStream"/> returns a <see cref="SecretMaskStream"/> that holds back the end of
/// each piece that could still be the beginning of a secret, so a secret that is split across two pieces is masked whole and no fragment of it is ever released.
/// </para>
/// <para>
/// <b>Device configuration.</b> A configuration can print secrets that are not connection secrets (password hashes, SNMP communities, keys). <see cref="MaskConfig"/> masks the literal secrets first and then applies the built-in redaction rules (see
/// <see cref="ConfigRedactor"/>) to the whole text. A masker belongs to no container, so it applies every built-in rule, whatever a container has removed from its own redaction of snapshots. Those rules work line by line and keep state across lines (a private key block),
/// so they are not applied to the pieces of a stream: a prompt that ends without a line break is never delayed.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// SecretMasker masker = new([options.Password, options.PrivilegedModeSecret]);
/// string safe = masker.Mask(deviceOutput);
///
/// SecretMaskStream stream = masker.OpenStream();
/// string released = stream.Push(chunk);
/// string rest = stream.Complete();
/// </code>
/// </example>
/// <seealso cref="SecretMaskStream"/>
/// <seealso cref="ConfigRedactor"/>
[SuppressMessage("Naming", "CA1708:Identifiers should differ by more than case", Justification = "MASK is the constant of the repository's UPPER_SNAKE_CASE rule and Mask is the method that masks; the constant is the text the method writes.")]
public sealed class SecretMasker
{
	/// <summary>The text that replaces a secret: eight asterisks, whatever the length of the secret. A masker of <see cref="ForCredentialDomain"/> writes <c>***</c> instead.</summary>
	public const string MASK = SecretSet.MASK;

	private const int MAX_FAILURE_CHAIN = 64;

	// The secrets of the calls that failed, by the exception each failed with, so that a layer above the client can mask them in a text about the failure.
	private static readonly ConditionalWeakTable<Exception, Func<SecretMasker>> _failedCalls = new();

	private readonly SecretSet _secrets;

	/// <summary>Initializes a new instance of the <see cref="SecretMasker"/> class.</summary>
	/// <param name="secrets">The literal secrets to mask. A <see langword="null"/> or empty entry, and an entry of fewer than three characters, is skipped; a repeated entry counts once.</param>
	/// <exception cref="ArgumentNullException"><paramref name="secrets"/> is <see langword="null"/>.</exception>
	/// <remarks>The collection is read once, here, and copied. It is a plain list of literals with no distinction between a
	/// password and an enable secret, because masking needs none: the values of the options of a client, of a resolved
	/// connection request and of any other source of secrets can be passed together.</remarks>
	public SecretMasker(IEnumerable<string?> secrets)
	{
		ArgumentNullException.ThrowIfNull(secrets);

		_secrets = new SecretSet(null, null, secrets);
	}

	private SecretMasker(SecretSet secrets)
	{
		_secrets = secrets;
	}

	/// <summary>Gets a masker that holds no secret.</summary>
	/// <value>A shared instance whose <see cref="IsEmpty"/> is <see langword="true"/>. It masks no literal; <see cref="MaskConfig"/> still applies the built-in redaction rules.</value>
	public static SecretMasker Empty { get; } = new([]);

	/// <summary>Creates the masker for the results and failures of an operation on a credential domain: it knows every secret that the options of the domain hold and every secret that its secrets contributors supply.</summary>
	/// <param name="options">The options of the domain.</param>
	/// <param name="contributors">The secrets contributors of the same domain, or <see langword="null"/> when it has none. Each one is asked once, by this call.</param>
	/// <param name="additionalSecret">One more secret of the host, for example the key of a keyed hash, or <see langword="null"/> for none.</param>
	/// <returns>A masker of the password, enable secret, private key and key passphrase of the options, of <paramref name="additionalSecret"/> and of the secrets of the contributors.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// It masks more than a masker made with the constructor, because text that leaves a session may carry a secret in another shape: it writes <c>***</c>, masks a secret of 4 or more characters wherever it occurs and a shorter
	/// one (1 to 3 characters) as a token, and masks a secret of several lines, such as a PEM key, also line by line (lines of 8 characters or more), with its line breaks written as <c>\n</c>, and unwrapped at any width.
	/// </para>
	/// <para>
	/// It knows the secrets it is given and no others: not the credentials a credential provider supplies per device, and not the content of a key file that an option names by its path.
	/// </para>
	/// </remarks>
	public static SecretMasker ForCredentialDomain(NetTillerOptions options, IEnumerable<ISecretsContributor>? contributors = null, string? additionalSecret = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string?> secrets = [options.Password, options.PrivilegedModeSecret, options.PrivateKey, options.PrivateKeyPassphrase, additionalSecret];
		if (contributors is not null)
		{
			foreach (ISecretsContributor contributor in contributors)
			{
				secrets.AddRange(contributor.GetSecrets());
			}
		}

		return new SecretMasker(new SecretSet(null, null, secrets, profile: SecretProfile.CredentialDomain));
	}

	/// <summary>Creates the masker of the secrets of one set of credentials, with the rules of a credential domain, so that the lines of a PEM are masked too. The user name is not a secret.</summary>
	/// <param name="credentials">The decoded credentials.</param>
	/// <returns>The masker.</returns>
	internal static SecretMasker ForCredentials(DeviceCredentials credentials)
	{
		ArgumentNullException.ThrowIfNull(credentials);

		return new SecretMasker(new SecretSet(null, null, SecretsOf(credentials), profile: SecretProfile.CredentialDomain));
	}

	/// <summary>Creates the masker of one call: the secrets of the options of the domain and of its contributors, and those of the credentials that the call signs in with.</summary>
	/// <param name="options">The options of the domain.</param>
	/// <param name="contributors">The secrets contributors of the domain.</param>
	/// <param name="credentials">The decoded credentials of the call.</param>
	/// <returns>The masker.</returns>
	internal static SecretMasker ForCall(NetTillerOptions options, IEnumerable<ISecretsContributor> contributors, DeviceCredentials credentials)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(contributors);
		ArgumentNullException.ThrowIfNull(credentials);

		List<string?> secrets = [options.Password, options.PrivilegedModeSecret, options.PrivateKey, options.PrivateKeyPassphrase, .. contributors.SelectMany(static contributor => contributor.GetSecrets()), .. SecretsOf(credentials)];
		return new SecretMasker(new SecretSet(null, null, secrets, profile: SecretProfile.CredentialDomain));
	}

	/// <summary>Gets the secrets the masker knows, for a transcript recorder.</summary>
	// What makes the masker of a call, for a failure of it: built only when something failed. Without credentials it masks the secrets of the domain.
	internal static Func<SecretMasker> Deferred(NetTillerOptions options, IReadOnlyCollection<ISecretsContributor> contributors, DeviceCredentials? credentials) =>
		() => credentials is null ? ForCredentialDomain(options, contributors) : ForCall(options, contributors, credentials);

	internal static void NoteFailedCall(Exception failure, Func<SecretMasker> secrets) => _failedCalls.AddOrUpdate(failure, secrets);

	/// <summary>Masks, in a text about the failure of a call, the secrets of that call: those of its credential domain and the credentials it signed in with.</summary>
	/// <param name="failure">The exception that the call of a NetTiller client or operation runner failed with, or an exception that wraps it.</param>
	/// <param name="text">The text, such as the message of the exception. It is masked as it is, so mask before you shorten it.</param>
	/// <returns>The masked text; <paramref name="text"/> itself when no call is known for the failure; <see langword="null"/> when <paramref name="text"/> is, or when the secrets of the call cannot be read, and the text must then be left out.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	/// <remarks>The exception itself is not changed: its message can still hold a secret. Use this for a text that leaves the process, such as a log or the recorded outcome of a task.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A secret that cannot be read, or a hostile exception chain, leaves the text out instead of replacing the failure that is being reported.")]
	public static string? MaskForFailure(Exception failure, string? text)
	{
		ArgumentNullException.ThrowIfNull(failure);

		try
		{
			string? masked = text;
			Stack<Exception> pending = new();
			pending.Push(failure);
			for (int inspected = 0; masked is not null && pending.TryPop(out Exception? current); inspected++)
			{
				if (inspected == MAX_FAILURE_CHAIN)
				{
					return null;
				}

				if (_failedCalls.TryGetValue(current, out Func<SecretMasker>? secrets))
				{
					masked = secrets().Mask(masked);
				}

				if (current is AggregateException aggregate)
				{
					foreach (Exception member in aggregate.InnerExceptions)
					{
						pending.Push(member);
					}
				}
				else if (current.InnerException is { } inner)
				{
					pending.Push(inner);
				}
			}

			return masked;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return null;
		}
	}

	internal SecretSet Secrets => _secrets;

	private static List<string?> SecretsOf(DeviceCredentials credentials)
	{
#pragma warning disable GBNP0003 // the experimental members of the endpoint credentials
		return
		[
			credentials.Password,
			credentials.PrivilegedModeSecret,
			credentials.PrivateKey,
			credentials.PrivateKeyPassphrase,
			credentials.Token,
			credentials.ClientCertificatePem,
			credentials.ClientCertificateKeyPem,
			.. credentials.Additional?.Values ?? [],
			BasicFormOf(credentials.Username, credentials.Password),
		];
#pragma warning restore GBNP0003
	}

	// The form in which the pair travels in basic authentication (RFC 7617 section 2), so that an echo of the header is masked too.
	private static string? BasicFormOf(string? username, string? password) =>
		string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password) ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));

	/// <summary>Gets whether the masker masks nothing.</summary>
	/// <value><see langword="true"/> when no secret it was given is long enough to be masked.</value>
	public bool IsEmpty => _secrets.IsEmpty;

	/// <summary>Replaces every occurrence of a secret with the mask of the masker: <see cref="MASK"/>, or <c>***</c> for a masker of <see cref="ForCredentialDomain"/>.</summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The masked text; the same instance when nothing was masked; <see cref="string.Empty"/> for <see langword="null"/>.</returns>
	/// <remarks>Safe to call from many threads at once. The thresholds are described in the remarks of the type.</remarks>
	public string Mask(string? text) => _secrets.Scrub(text);

	/// <summary>Determines whether a text holds a secret that <see cref="Mask"/> would mask.</summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when <see cref="Mask"/> would change the text; <see langword="false"/> for <see langword="null"/>, for empty text and for text that holds no secret.</returns>
	/// <remarks>
	/// The same token rule as <see cref="Mask"/> applies: a secret of three to seven characters inside a longer word is not a secret there, so it is not contained, and a secret of fewer than three characters is never contained. A caller that refuses to write
	/// text in which a secret survived asks this method instead of searching for the literal, which would refuse every text where a short secret sits inside a word.
	/// </remarks>
	public bool ContainsSecret(string? text) => _secrets.Contains(text);

	/// <summary>Masks the literal secrets in device configuration text, and then the secrets that the configuration rules know.</summary>
	/// <param name="text">The configuration text.</param>
	/// <param name="extraLinePatterns">Additional line patterns, typically <see cref="NetTillerOptions.SecretLinePatterns"/>; <see langword="null"/> for none. Blank entries are ignored.</param>
	/// <returns>The text with the literal secrets replaced by the mask of the masker (see <see cref="Mask"/>) and the values that the built-in redaction rules find replaced by <see cref="ConfigRedactor.MASK"/>; the same instance when nothing was masked.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">An extra pattern is not a valid regular expression.</exception>
	/// <remarks>
	/// <para>
	/// The literals go first, so a configuration line that prints a connection secret (<c>enable secret 5 hunter2-secret</c>) keeps the mask of the literal: the built-in redaction rules leave a value that is a run of eight asterisks alone, so
	/// the result is stable and masking it again changes nothing. The rules are applied to the whole text, because they need the lines around a line (a private key block, a key chain), and this method is not meant for the pieces of a stream.
	/// </para>
	/// <para>
	/// Strict like <see cref="ConfigRedactor.Redact(string, IEnumerable{string})"/>, and unlike <see cref="Mask"/>: a <see langword="null"/> text and an invalid pattern throw, because skipping a pattern would silently leak what it was meant to hide.
	/// </para>
	/// </remarks>
	public string MaskConfig(string text, IEnumerable<string>? extraLinePatterns = null)
	{
		ArgumentNullException.ThrowIfNull(text);

		return ConfigRedaction.Default.Redact(_secrets.Scrub(text), extraLinePatterns);
	}

	/// <summary>Opens a stream that masks text that arrives in pieces.</summary>
	/// <returns>A new <see cref="SecretMaskStream"/> that holds nothing yet. Streams of one masker are independent of each other.</returns>
	public SecretMaskStream OpenStream() => new(_secrets);

	/// <inheritdoc/>
	public override string ToString() => "SecretMasker { redacted }";
}
