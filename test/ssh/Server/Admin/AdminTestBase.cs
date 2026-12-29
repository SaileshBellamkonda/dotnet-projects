// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// The time limit, the administrator and the reading of client streams.
/// </summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "Public test classes derive from it.")]
public abstract class AdminTestBase : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	/// <summary>Sets the time every test gets.</summary>
	protected AdminTestBase() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	/// <summary>Gets the token of the test.</summary>
	/// <value>Cancelled after 30 seconds.</value>
	protected CancellationToken Token => _timeout.Token;

	/// <summary>Gets the administrator the authorizer allows.</summary>
	/// <value><c>ops</c>.</value>
	protected static SshAdminPrincipal Ops { get; } = new("ops");

	/// <summary>Frees the token of the test.</summary>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>Frees the token of the test.</summary>
	/// <param name="disposing">Whether managed resources are freed.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			_timeout.Dispose();
		}
	}

	/// <summary>Reads until the text holds <paramref name="marker"/>.</summary>
	/// <param name="stream">What is read.</param>
	/// <param name="marker">What is waited for.</param>
	/// <returns>A task that returns everything read.</returns>
	protected async Task<string> ReadUntilAsync(Stream stream, string marker)
	{
		ArgumentNullException.ThrowIfNull(stream);
		StringBuilder text = new();
		byte[] buffer = new byte[4096];

		while (!text.ToString().Contains(marker, StringComparison.Ordinal))
		{
			int read = await stream.ReadAsync(buffer, Token);
			Assert.True(read > 0, $"The stream ended after: {text}");
			text.Append(Encoding.UTF8.GetString(buffer, 0, read));
		}

		return text.ToString();
	}

	/// <summary>Waits for a connection to end and gives the reason its calls report.</summary>
	/// <param name="connection">The connection of a client.</param>
	/// <returns>A task that returns the reason of the disconnect.</returns>
	protected async Task<SshDisconnectReason?> DisconnectReasonAsync(ISshConnection connection)
	{
		ArgumentNullException.ThrowIfNull(connection);
		await connection.Closed.WaitAsync(Token);
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(
			async () => await connection.OpenChannelAsync("session", cancellationToken: Token));

		return ended.Disconnect?.Reason;
	}
}
