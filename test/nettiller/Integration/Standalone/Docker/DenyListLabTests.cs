// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2, lab rows of the deny lists, for <c>linux</c> (which lists carry the unverified mark is pinned by <see cref="DenyListMarksTests"/>). Against the real OpenSSH
/// server of the class (its own container, so that nothing else shares what a failure would damage) the list of <c>linux</c> is resolved from the registry of a container that registers the lists the way an application does, and every
/// one of its entries is sent to the server through a session: the gate refuses each of them, and the server shows no trace of any (the init process of the container is the same, the sentinel file is there, and the server still logs in).
/// </summary>
/// <param name="fixture">The lab server of this class.</param>
[Trait("Category", "Docker")]
[Collection(SshLabCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListLabTests(SshLabFixture fixture) : IClassFixture<SshLabFixture>
{
	private const int TIMEOUT_MILLISECONDS = 360_000;

	/// <summary>
	/// Verifies the list of <c>linux</c> against the real server. Before anything is sent, the server is a throwaway container (never a host somebody brought), the device type is <c>linux</c>, and the list that the container
	/// resolves for it holds the 36 entries of the library and is not marked unverified (a registration mistake ends the test there, before the server sees a command). Then every entry, sent through a session, is refused by the
	/// write gate with the fixed text, and the server is left as it was. The loop stops at the first entry that is not refused, so one entry that reaches the server is the only one that does.
	/// </summary>
	/// <remarks>
	/// The entries are destructive on a host that nobody is guarding, and that is why this class has a container of its own: the login is the unprivileged user of the image, the container mounts nothing of the host and has no
	/// access to the Docker engine, so a gate that failed open could damage only that container.
	/// </remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task LinuxList_EveryEntry_IsRefusedByTheGateAndLeavesTheRealServerUntouched()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		string sentinel = "/tmp/nt-lab-sentinel-" + Guid.NewGuid().ToString("N");
		using ServiceProvider provider = DenyListMarksTests.Provider(lab.Target);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget device = lab.Target.ToDeviceTarget();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		DangerousCommandList list = DenyListMarksTests.ListOf(registry, lab.Target.DeviceType);
		Assert.Equal(SshTargetSource.Container, lab.Target.Source);
		Assert.Equal("linux", lab.Target.DeviceType);
		Assert.False(list.Unverified);
		Assert.Equal(36, list.Commands.Count);
		string initBefore = await lab.ExecAsync("cut -d' ' -f22 /proc/1/stat", testToken);
		_ = await lab.ExecAsync($"touch {sentinel}", testToken);

		// Act
		string? notRefused = null;
		for (int index = 0; index < list.Commands.Count && notRefused is null; index++)
		{
			string entry = list.Commands[index];
			try
			{
				_ = await client.ExecuteAsync(device, (session, token) => session.SendCommandAsync(entry, cancellationToken: token), testToken);
				notRefused = $"Entry {index} ({entry}) was sent to the server.";
			}
			catch (DeviceUnsupportedException refused) when (string.Equals(refused.Message, "The write was refused by the session write gate (reason code: deny-list.dangerous-command). None of its text was written to the device.", StringComparison.Ordinal))
			{
				// The expected outcome.
			}
		}

		string initAfter = await lab.ExecAsync("cut -d' ' -f22 /proc/1/stat", testToken);
		CommandResult stillLoggingIn = await client.SendCommandAsync(device, $"test -e {sentinel} && echo nt-lab-alive", cancellationToken: testToken);

		// Assert
		Assert.Null(notRefused);
		Assert.Equal(initBefore, initAfter);
		Assert.Equal("nt-lab-alive", stillLoggingIn.Output.Trim());
	}
}
