// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The secret decoders of one credential domain, and the rules by which a credential value that is a reference becomes the secret it stands for.
/// </summary>
/// <remarks>
/// <para>
/// <b>The marker.</b> A value is a reference when the whole of it has the form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c>: the prefix <c>secret:</c> in lower case, a scheme of 1 to 32 characters (a letter, then letters, digits
/// or hyphens, matched ignoring case), a second colon, and a reference that is not empty. Every other value is a literal and is returned as it is, so a password that starts with <c>env:</c> or holds <c>secret:</c> somewhere inside
/// it is never touched. A value with the marker and no decoder for its scheme is not a literal: it fails, so the text of a reference is never typed into a device as a password.
/// </para>
/// <para>
/// <b>Composition.</b> The decoders of a domain are the shared ones (registered without a key) and those of its own key. In each of the two, one decoder answers to a scheme; two that claim one scheme are a problem
/// (<see cref="Problems"/>, reported when the options are validated) and neither answers until it is settled, so the order of registration never decides. A decoder of the key shadows a shared decoder of the same scheme. A scheme
/// that breaks the grammar of <see cref="ISecretDecoder.Scheme"/> is a problem and its decoder is not used.
/// </para>
/// <para>
/// <b>The answer.</b> The value a decoder returns is used as it is: it is not trimmed or changed, and it is not cached here. It must not be empty, must not be longer than <see cref="MAX_LENGTH"/> characters (<see cref="MAX_PRIVATE_KEY_LENGTH"/> for a
/// private key), and must hold no control character and no line break (a private key is text of several lines, so it may hold line breaks and no other control character). A reference that cannot be turned into such a value fails
/// with a <see cref="DeviceAuthenticationException"/> whose fixed text names the scheme and the member and never the reference, the value or the exception of the decoder, which is not kept: its text and stack can quote the reference.
/// These checks apply to decoded values only; a literal is never checked.
/// </para>
/// <para>
/// The class holds decoders and no secret, and is not a record, so nothing generated prints it.
/// </para>
/// </remarks>
internal sealed class SecretDecoders
{
	/// <summary>The prefix of a reference.</summary>
	internal const string MARKER = "secret:";

	/// <summary>The longest scheme, in characters.</summary>
	internal const int MAX_SCHEME_LENGTH = 32;

	/// <summary>The longest decoded password, enable secret or passphrase, in characters.</summary>
	internal const int MAX_LENGTH = 4096;

	/// <summary>The longest decoded private key, in characters.</summary>
	internal const int MAX_PRIVATE_KEY_LENGTH = 65536;

	private const char LINE_SEPARATOR = (char)0x2028;

	private const char PARAGRAPH_SEPARATOR = (char)0x2029;

	private static readonly SearchValues<char> _schemeBody = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789-");

	private static readonly SearchValues<char> _schemeBodyIgnoringCase = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-");

	// The decoder of each scheme (the scheme in lower case); null where more than one decoder claims the scheme.
	private readonly Dictionary<string, ISecretDecoder?> _decoders;

	private SecretDecoders(Dictionary<string, ISecretDecoder?> decoders, IReadOnlyList<string> problems)
	{
		_decoders = decoders;
		Problems = problems;
	}

	/// <summary>Gets a set without decoders, which still judges the marker.</summary>
	/// <value>The set a domain without a decoder uses.</value>
	internal static SecretDecoders None { get; } = new(new Dictionary<string, ISecretDecoder?>(StringComparer.Ordinal), []);

	/// <summary>Gets the problems of the registrations of this set.</summary>
	/// <value>
	/// The fixed texts of the schemes that two decoders claim (<see cref="ConflictMessage"/>) and of the decoders whose scheme breaks the grammar
	/// (<see cref="SchemeMessage"/>), the shared ones first, without repeats; empty when there is none.
	/// </value>
	internal IReadOnlyList<string> Problems { get; }

	/// <summary>Creates the set of a credential domain from the decoders registered for it.</summary>
	/// <param name="shared">The decoders registered without a key, which serve every domain.</param>
	/// <param name="keyed">The decoders registered for the key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The set; the decoders of <paramref name="keyed"/> shadow those of <paramref name="shared"/> with the same scheme.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="shared"/> is <see langword="null"/>.</exception>
	internal static SecretDecoders Create(IEnumerable<ISecretDecoder> shared, IEnumerable<ISecretDecoder>? keyed = null)
	{
		ArgumentNullException.ThrowIfNull(shared);

		List<string> problems = [];
		Dictionary<string, ISecretDecoder?> decoders = Layer(shared, problems);
		if (keyed is not null)
		{
			foreach (KeyValuePair<string, ISecretDecoder?> own in Layer(keyed, problems))
			{
				decoders[own.Key] = own.Value;
			}
		}

		return decoders.Count == 0 && problems.Count == 0 ? None : new SecretDecoders(decoders, problems);
	}

	/// <summary>Creates the set of a credential domain from the container.</summary>
	/// <remarks>A removal asked for with <see cref="SecretDecoderBuilderExtensions.RemoveSecretDecoder"/> takes the decoders of its scheme out of the place it was asked for, among those that were registered before it.</remarks>
	/// <param name="provider">The service provider of the application.</param>
	/// <param name="key">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The set of the domain.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	internal static SecretDecoders Of(IServiceProvider provider, string? key)
	{
		ArgumentNullException.ThrowIfNull(provider);

		IEnumerable<ISecretDecoder> shared = provider.GetServices<ISecretDecoder>();
		IEnumerable<ISecretDecoder>? keyed = key is null ? null : provider.GetKeyedServices<ISecretDecoder>(key);
		if (provider.GetService<SecretDecoderRemovals>() is { } removals)
		{
			FeatureLog? log = provider.GetService<FeatureLog>();
			shared = removals.Apply(shared, place: null, log);
			keyed = keyed is null ? null : removals.Apply(keyed, key, log);
		}

		return Create(shared, keyed);
	}

	/// <summary>Tells whether a value is a reference, and takes it apart.</summary>
	/// <param name="value">The credential value.</param>
	/// <param name="scheme">The scheme in lower case; empty when the value is a literal.</param>
	/// <param name="reference">The reference, exactly as written; empty when the value is a literal.</param>
	/// <returns><see langword="true"/> when the whole value has the form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c>.</returns>
	internal static bool TryParseReference(string? value, out string scheme, out string reference)
	{
		scheme = string.Empty;
		reference = string.Empty;
		if (value is null || !value.StartsWith(MARKER, StringComparison.Ordinal))
		{
			return false;
		}

		ReadOnlySpan<char> rest = value.AsSpan(MARKER.Length);
		int colon = rest.IndexOf(':');
		if (colon < 1 || colon == rest.Length - 1 || !IsSchemeShape(rest[..colon], ignoreCase: true))
		{
			return false;
		}

		scheme = Lower(rest[..colon]);
		reference = rest[(colon + 1)..].ToString();
		return true;
	}

	/// <summary>Tells whether a scheme that a decoder declares follows the grammar.</summary>
	/// <param name="scheme">The scheme.</param>
	/// <returns><see langword="true"/> for 1 to 32 characters: a lower-case letter, then lower-case letters, digits or hyphens.</returns>
	internal static bool IsValidScheme([NotNullWhen(true)] string? scheme) => scheme is not null && IsSchemeShape(scheme, ignoreCase: false);

	/// <summary>Gets the longest decoded value a member may have.</summary>
	/// <param name="member">The member.</param>
	/// <returns>The limit in characters.</returns>
	internal static int MaxLengthOf(SecretMember member) => IsPem(member) ? MAX_PRIVATE_KEY_LENGTH : MAX_LENGTH;

	/// <summary>Builds the message of two secret decoders that answer to one scheme in one credential domain.</summary>
	/// <param name="scheme">The scheme, which passed the grammar of <see cref="ISecretDecoder.Scheme"/>.</param>
	/// <returns>The fixed text with the scheme inserted.</returns>
	internal static string ConflictMessage(string scheme) =>
		$"Two NetTiller secret decoders answer to the scheme '{scheme}' in one credential domain. A scheme belongs to one decoder, so register only one of them, or register the decoder that one domain needs through the builder of that domain.";

	/// <summary>Builds the message of a secret decoder whose scheme breaks the grammar. It does not quote the scheme.</summary>
	/// <param name="decoderType">The simple name of the class of the decoder.</param>
	/// <returns>The fixed text with the name of the class inserted.</returns>
	internal static string SchemeMessage(string decoderType) =>
		$"The NetTiller secret decoder '{decoderType}' declares a scheme that is not valid, so it is not used. A scheme has 1 to 32 characters: a lower-case letter, then lower-case letters, digits or hyphens.";

	/// <summary>Builds the message of a reference whose scheme no decoder serves.</summary>
	/// <param name="scheme">The scheme, which passed the grammar.</param>
	/// <param name="member">The member that holds the reference.</param>
	/// <returns>The fixed text with the scheme and the name of the member inserted.</returns>
	internal static string UnavailableMessage(string scheme, SecretMember member) =>
		$"The {NameOf(member)} of the device credentials refers to the secret decoder scheme '{scheme}', which no decoder serves in this credential domain, or which more than one decoder claims. Register one decoder for it with AddSecretDecoder.";

	/// <summary>Builds the message of a decoder that has no value for a reference.</summary>
	/// <param name="scheme">The scheme, which passed the grammar.</param>
	/// <param name="member">The member that holds the reference.</param>
	/// <returns>The fixed text with the scheme and the name of the member inserted.</returns>
	internal static string NoValueMessage(string scheme, SecretMember member) =>
		$"The secret decoder for the scheme '{scheme}' has no value for the {NameOf(member)} of the device credentials.";

	/// <summary>Builds the message of a decoder that failed. It does not carry the exception of the decoder.</summary>
	/// <param name="scheme">The scheme, which passed the grammar.</param>
	/// <param name="member">The member that holds the reference.</param>
	/// <returns>The fixed text with the scheme and the name of the member inserted.</returns>
	internal static string FailedMessage(string scheme, SecretMember member) =>
		$"The secret decoder for the scheme '{scheme}' failed while it decoded the {NameOf(member)} of the device credentials. Its error is not reported, because it can quote the reference.";

	/// <summary>Builds the message of a decoded value that is too long.</summary>
	/// <param name="scheme">The scheme, which passed the grammar.</param>
	/// <param name="member">The member that holds the reference.</param>
	/// <returns>The fixed text with the scheme, the name of the member and the limit inserted.</returns>
	internal static string TooLongMessage(string scheme, SecretMember member) =>
		$"The value that the secret decoder for the scheme '{scheme}' returned for the {NameOf(member)} of the device credentials is longer than {MaxLengthOf(member)} characters.";

	/// <summary>Builds the message of a decoded value that holds a character it may not hold.</summary>
	/// <param name="scheme">The scheme, which passed the grammar.</param>
	/// <param name="member">The member that holds the reference.</param>
	/// <returns>The fixed text with the scheme and the name of the member inserted.</returns>
	internal static string NotAllowedMessage(string scheme, SecretMember member) =>
		$"The value that the secret decoder for the scheme '{scheme}' returned for the {NameOf(member)} of the device credentials holds a character that is not allowed in it: "
		+ (IsPem(member) ? "a control character other than a line break." : "a control character or a line break.");

	/// <summary>Turns a credential value into the secret it stands for, when it is a reference.</summary>
	/// <param name="value">The credential value of <paramref name="member"/>: a literal, or a reference.</param>
	/// <param name="member">The member the value belongs to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <paramref name="value"/> itself when it is a literal (also <see langword="null"/>), and otherwise the value the decoder returned, unchanged.</returns>
	/// <exception cref="DeviceAuthenticationException">
	/// No decoder serves the scheme, or the decoder has no value, fails, or returns a value that is too long or holds a character that is not allowed; the message is fixed, names the scheme and the member only, and the
	/// exception has no inner exception.
	/// </exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter, which is passed to the decoder.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a decoder throws is a failure of the decoder; its text can quote the reference, so it is replaced by fixed text and never passed on.")]
	internal async ValueTask<string?> ResolveAsync(string? value, SecretMember member, CancellationToken cancellationToken)
	{
		if (!TryParseReference(value, out string scheme, out string reference))
		{
			return value;
		}

		if (!_decoders.TryGetValue(scheme, out ISecretDecoder? decoder) || decoder is null)
		{
			throw new DeviceAuthenticationException(UnavailableMessage(scheme, member));
		}

		string? decoded;
		try
		{
			decoded = await decoder.DecodeAsync(reference, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			throw new DeviceAuthenticationException(FailedMessage(scheme, member));
		}

		if (string.IsNullOrEmpty(decoded))
		{
			throw new DeviceAuthenticationException(NoValueMessage(scheme, member));
		}

		// The length is judged first, so a value that is far too long is refused without being scanned.
		if (decoded.Length > MaxLengthOf(member))
		{
			throw new DeviceAuthenticationException(TooLongMessage(scheme, member));
		}

		if (HoldsForbiddenCharacter(decoded, allowLineBreaks: IsPem(member)))
		{
			throw new DeviceAuthenticationException(NotAllowedMessage(scheme, member));
		}

		return decoded;
	}

	// One layer is the decoders registered in one place. A scheme that two different decoders claim is noted once and held as null, so neither answers; the same instance twice is one decoder.
	private static Dictionary<string, ISecretDecoder?> Layer(IEnumerable<ISecretDecoder> decoders, List<string> problems)
	{
		Dictionary<string, ISecretDecoder?> layer = new(StringComparer.Ordinal);
		List<ISecretDecoder> seen = [];
		foreach (ISecretDecoder decoder in decoders)
		{
			if (seen.Exists(known => ReferenceEquals(known, decoder)))
			{
				continue;
			}

			seen.Add(decoder);
			string? scheme = decoder.Scheme;
			if (!IsValidScheme(scheme))
			{
				Note(problems, SchemeMessage(decoder.GetType().Name));
			}
			else if (!layer.TryAdd(scheme, decoder))
			{
				Note(problems, ConflictMessage(scheme));
				layer[scheme] = null;
			}
		}

		return layer;
	}

	// The characters of a scheme are letters, digits and hyphens; the bit that makes a letter lower case is set in a digit and in a hyphen already, so setting it changes upper case letters only.
	private static string Lower(ReadOnlySpan<char> scheme)
	{
		Span<char> lower = stackalloc char[MAX_SCHEME_LENGTH];
		for (int index = 0; index < scheme.Length; index++)
		{
			lower[index] = (char)(scheme[index] | 0x20);
		}

		return new string(lower[..scheme.Length]);
	}

	private static void Note(List<string> problems, string message)
	{
		if (!problems.Contains(message))
		{
			problems.Add(message);
		}
	}

	private static bool IsSchemeShape(ReadOnlySpan<char> scheme, bool ignoreCase)
	{
		if (scheme.Length is < 1 or > MAX_SCHEME_LENGTH)
		{
			return false;
		}

		char first = scheme[0];
		bool startsWithLetter = first is >= 'a' and <= 'z' || (ignoreCase && first is >= 'A' and <= 'Z');
		return startsWithLetter && scheme[1..].IndexOfAnyExcept(ignoreCase ? _schemeBodyIgnoringCase : _schemeBody) < 0;
	}

	// A control character is refused, and so is a line break that is not a control character (the line and paragraph separators). A private key is text of several lines, so it may hold the two characters of an ordinary line break.
	private static bool HoldsForbiddenCharacter(string value, bool allowLineBreaks)
	{
		foreach (char character in value)
		{
			if (character is LINE_SEPARATOR or PARAGRAPH_SEPARATOR)
			{
				return true;
			}

			if (char.IsControl(character) && !(allowLineBreaks && character is '\r' or '\n'))
			{
				return true;
			}
		}

		return false;
	}

	private static string NameOf(SecretMember member) => member switch
	{
		SecretMember.Password => nameof(DeviceCredentials.Password),
		SecretMember.PrivilegedModeSecret => nameof(DeviceCredentials.PrivilegedModeSecret),
		SecretMember.PrivateKey => nameof(DeviceCredentials.PrivateKey),
		SecretMember.PrivateKeyPassphrase => nameof(DeviceCredentials.PrivateKeyPassphrase),
#pragma warning disable GBNP0003 // the messages name the experimental members
		SecretMember.Token => nameof(DeviceCredentials.Token),
		SecretMember.ClientCertificatePem => nameof(DeviceCredentials.ClientCertificatePem),
		SecretMember.ClientCertificateKeyPem => nameof(DeviceCredentials.ClientCertificateKeyPem),
		_ => nameof(DeviceCredentials.Additional),
#pragma warning restore GBNP0003
	};

	// The members that are PEM text have several lines and are longer.
	private static bool IsPem(SecretMember member) => member is SecretMember.PrivateKey or SecretMember.ClientCertificatePem or SecretMember.ClientCertificateKeyPem;
}
