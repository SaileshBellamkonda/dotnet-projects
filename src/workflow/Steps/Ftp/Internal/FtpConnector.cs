// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Opens a signed-in FTP session with what a connection of type <c>ftp</c> says.</summary>
/// <param name="secrets">Reads the settings that may be secret references: the server, the port, the user name and the password.</param>
internal sealed class FtpConnector(IConnectionSecrets secrets)
{
	/// <summary>The connection type of an FTP server.</summary>
	public const string TYPE = "ftp";

	/// <summary>Gets the reader of the settings of a connection.</summary>
	internal IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets how a client reaches the server and signs in.</summary>
	/// <remarks>The tests replace it, to stand in for a server. Nothing else may: it is what checks the certificate.</remarks>
	internal Func<FtpConnectionSettings, CancellationToken, Task<IFtpConnection>> Connect { get; init; } = ConnectWithFluentFtpAsync;

	/// <summary>Reads the settings of a connection, connects to its server and signs in.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether a connection may say that it uses no TLS.</param>
	/// <param name="secretForms">
	/// Receives every form in which the server could repeat the password, and the host when it comes from a secret, also when the call fails.
	/// </param>
	/// <param name="cancellationToken">A token that cancels the connect and the sign-in.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the signed-in session, which the caller disposes.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public Task<IFtpConnection> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	private static Task<IFtpConnection> ConnectWithFluentFtpAsync(FtpConnectionSettings settings, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
