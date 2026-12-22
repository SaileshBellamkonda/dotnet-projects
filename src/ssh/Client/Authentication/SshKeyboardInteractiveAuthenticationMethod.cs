// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The <c>keyboard-interactive</c> method of a client, whose questions a prompt handler answers.
/// </summary>
/// <remarks>
/// <para>
/// Names, instructions and questions of the server reach the handler with their control characters escaped. A round
/// without questions reaches it too and is answered with no responses. An empty question, more questions than
/// <see cref="SshClientAuthenticationOptions.MaximumPrompts"/> or a message that does not belong here ends the
/// connection, and after <see cref="SshClientAuthenticationOptions.MaximumPromptRounds"/> rounds the method gives up.
/// Every answer is overwritten with zeros once used and none reaches a log or an exception.
/// </para>
/// <para>
/// Specification: RFC 4256 sections 3.1 to 3.4.
/// </para>
/// </remarks>
public sealed class SshKeyboardInteractiveAuthenticationMethod : ISshClientAuthenticationMethod
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshKeyboardInteractiveAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="handler">What answers the questions.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> is <see langword="null"/>.</exception>
	public SshKeyboardInteractiveAuthenticationMethod(ISshPromptHandler handler) => throw new NotImplementedException();

	/// <summary>Gets the preferred submethods sent with the request.</summary>
	/// <value>Names separated by commas; empty, the default, for no preference.</value>
	public string Submethods { get; init; } = string.Empty;

	/// <inheritdoc/>
	public string Name => "keyboard-interactive";

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
