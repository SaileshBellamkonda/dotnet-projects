// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Turns a reference to a secret into the secret, so that a credential does not have to be written into the options or the target: a vault, an environment variable or a file can hold it instead.
/// </summary>
/// <remarks>
/// <para>
/// <b>The reference marker.</b> A credential value is a reference when the whole of it has the form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c>, for example <c>secret:vault:network/core-router</c>. The prefix
/// <c>secret:</c> is lower case and exact, the scheme is 1 to 32 characters (a letter, then letters, digits or hyphens, compared ignoring case) and the reference is everything after the second colon and is not empty.
/// Every other value is a literal and is never touched, so a password that merely starts with <c>env:</c>, or holds <c>secret:</c> somewhere inside it, stays a password. The marker applies to the <see cref="DeviceCredentials.Password"/>,
/// <see cref="DeviceCredentials.PrivilegedModeSecret"/>, <see cref="DeviceCredentials.PrivateKey"/> and <see cref="DeviceCredentials.PrivateKeyPassphrase"/> of the credentials that a call uses, whether they come from the
/// <see cref="DeviceTarget"/>, from the <see cref="IDeviceCredentialProvider"/> or from <see cref="NetTillerOptions"/>; it does not apply to the user name, to a key path or to the commands of a configuration.
/// The scheme names the decoder: <see cref="Scheme"/> of the decoder that is registered for it decodes the reference.
/// </para>
/// <para>
/// <b>Contract.</b> The client calls <see cref="DecodeAsync"/> once for each reference of each connection it resolves, never once for each command of a session, and does not cache the result: a decoder that wants to cache a
/// value for a while (a vault lookup is slow) does so itself, and it is also the one that decides when a cached value is stale. An implementation:
/// </para>
/// <list type="bullet">
/// <item><description>is registered as a singleton and is called by many calls at once, so it <b>must be thread-safe</b>;</description></item>
/// <item><description><b>must never log or print the reference or the value</b>, put either in an exception message, or keep either in a telemetry tag: the reference names where the secret is and the value is the secret;</description></item>
/// <item><description>returns <see langword="null"/> (or an empty string) when it does not know the reference, and throws only for a failure of its infrastructure (the vault cannot be reached, the file cannot be read);</description></item>
/// <item><description>returns the value exactly as it is to be used: Core neither trims nor changes it, so a decoder that reads a file removes the final line break itself.</description></item>
/// </list>
/// <para>
/// <b>What Core does with the answer.</b> The caller maps an unknown scheme, a <see langword="null"/> or empty answer and an exception to a fixed <see cref="DeviceAuthenticationException"/> that names the scheme and the
/// credential, never the reference, the value or the text of the exception (the exception is not kept, because its text and stack can quote the reference). A cancellation of the caller passes through as it is. A value of a
/// password, an enable secret or a passphrase that holds a control character or a line break, or is longer than 4096 characters, is refused with fixed text, and so is a private key longer than 65536 characters or one with
/// a control character other than a line break. The decoded values are scrubbed from the transcript, the logs and the text of exceptions exactly as literal values are.
/// </para>
/// <para>
/// <b>Registration.</b> <see cref="SecretDecoderBuilderExtensions.AddSecretDecoder{T}"/> registers a decoder. One added through the default builder serves every credential domain; one added through a keyed builder serves that domain
/// only, and shadows the shared decoder of the same scheme there. Two decoders for one scheme in one domain are reported when the options are validated. Core ships no decoder: a decoder that reads the environment or a file is an
/// application's (or a plugin's) own, because what it may read is a decision of the host.
/// </para>
/// <para>
/// A decoder is created while the options of NetTiller are validated (to check its scheme), so its constructor must not read those options or resolve the client.
/// </para>
/// </remarks>
public interface ISecretDecoder
{
	/// <summary>Gets the scheme this decoder answers to.</summary>
	/// <value>A name of 1 to 32 characters: a lower-case letter, then lower-case letters, digits or hyphens (for example <c>vault</c> or <c>env</c>). A reference is routed to the decoder by this name, compared ignoring case.</value>
	string Scheme { get; }

	/// <summary>Decodes a reference.</summary>
	/// <param name="reference">The part of the credential value after <c>secret:&lt;scheme&gt;:</c>, exactly as written; it is not empty.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The value the reference stands for, exactly as it is to be used; <see langword="null"/> (or an empty string) when the reference is not known.</returns>
	/// <remarks>
	/// The implementation throws only for a failure of its infrastructure; the caller replaces the exception with a fixed one. It never logs or prints the reference or the value.
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken);
}
