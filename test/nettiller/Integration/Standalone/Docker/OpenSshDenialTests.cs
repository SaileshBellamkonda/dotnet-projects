// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DotNet.Testcontainers.Containers;

using Microsoft.Extensions.Configuration;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2, governance rows: the deny lists against a real OpenSSH server. A command that a list denies leaves no trace on the server: the command would have created a file of its own, and the file is looked for from inside
/// the container after the run, not through the client under test. Every denial row has its control in the same test, a client whose list holds another entry (so the gate is registered and asked, and lets the command through)
/// that runs the very same command and leaves the file, so a denial that only holds because nothing reached the server for another reason cannot pass.
/// </summary>
/// <param name="fixture">The shared SSH server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenSshDenialTests(SshTargetFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const string PREFLIGHT_MESSAGE = "The request was refused by the command policy (reason code: deny-list.dangerous-command). Nothing was sent to the device.";

	private const string GATE_MESSAGE = "A command was refused by the session write gate (reason code: deny-list.dangerous-command). ";

	private const string UNRELATED_ENTRY = "nt-it-unrelated-entry";

	private static string Marker() => "/tmp/nt-deny-" + Guid.NewGuid().ToString("N");

	private static string Touch(string marker) => $"touch {marker}";

	private static TargetClient Governed(SshTarget target, string deniedEntry, bool elevate = false) =>
		TargetClient.Create(
			target,
			options => options.PrivilegedModeSecret = elevate ? target.Secret : null,
			builder =>
			{
				_ = builder.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
				_ = builder.ConfigureDrivers(drivers => drivers.AddDangerousCommandLists(target.DeviceType, new DangerousCommandList { Commands = [deniedEntry] }));
			});

	private static async Task<bool> ExistsAsync(IContainer container, string path, CancellationToken cancellationToken)
	{
		ExecResult result = await container.ExecAsync(["sh", "-c", $"test -e {path}"], cancellationToken);
		return result.ExitCode == 0;
	}

	private static async Task RemoveAsync(IContainer container, params IEnumerable<string> paths) =>
		_ = await container.ExecAsync(["sh", "-c", $"rm -f {string.Join(' ', paths)}"], CancellationToken.None);

	#region Batch

	/// <summary>
	/// Verifies a typed batch: the whole list is checked against the deny list before anything is sent, so a list with a denied command at its end is refused with the fixed text of the policy and none of its commands ran,
	/// the allowed one in front of it included. The control runs the same list against a client whose list denies something else, and both files are there.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandsAsync_WhenTheListDeniesACommandOfTheBatch_RunsNoneOfThem()
	{
		// Arrange
		(SshTarget target, IContainer container) = await fixture.RequireContainerAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		string allowedMarker = Marker();
		string deniedMarker = Marker();
		string controlAllowed = Marker();
		string controlDenied = Marker();

		try
		{
			using TargetClient control = Governed(target, UNRELATED_ENTRY);
			using TargetClient governed = Governed(target, Touch(deniedMarker));

			// Act
			_ = await control.Client.SendCommandsAsync(control.DeviceTarget, [Touch(controlAllowed), Touch(controlDenied)], cancellationToken: testToken);
			DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(
				() => governed.Client.SendCommandsAsync(governed.DeviceTarget, [Touch(allowedMarker), Touch(deniedMarker)], cancellationToken: testToken));

			// Assert
			Assert.True(await ExistsAsync(container, controlAllowed, testToken), "The control batch did not run its first command.");
			Assert.True(await ExistsAsync(container, controlDenied, testToken), "The control batch did not run its second command.");
			Assert.Equal(PREFLIGHT_MESSAGE, refused.Message);
			Assert.False(await ExistsAsync(container, allowedMarker, testToken), "A command of a refused batch ran.");
			Assert.False(await ExistsAsync(container, deniedMarker, testToken), "The denied command ran.");
		}
		finally
		{
			await RemoveAsync(container, allowedMarker, deniedMarker, controlAllowed, controlDenied);
		}
	}

	/// <summary>
	/// Verifies the write gate of the session, which is where a batch of the workflow and Durable Task steps is checked, command by command: the allowed command in front of the denied one runs (the documented limit of a batch
	/// that goes through a session), the denied one is refused with the text of the gate and leaves no file, and the control, with a list that denies something else, runs both.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ExecuteAsync_WhenTheListDeniesACommandOfTheSession_RunsThoseBeforeItAndNotTheDeniedOne()
	{
		// Arrange
		(SshTarget target, IContainer container) = await fixture.RequireContainerAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		string allowedMarker = Marker();
		string deniedMarker = Marker();
		string controlAllowed = Marker();
		string controlDenied = Marker();

		try
		{
			using TargetClient control = Governed(target, UNRELATED_ENTRY);
			using TargetClient governed = Governed(target, Touch(deniedMarker));

			// Act
			await control.Client.ExecuteAsync(
				control.DeviceTarget,
				async (session, token) =>
				{
					_ = await session.SendCommandAsync(Touch(controlAllowed), cancellationToken: token);
					return await session.SendCommandAsync(Touch(controlDenied), cancellationToken: token);
				},
				testToken);
			DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => governed.Client.ExecuteAsync(
				governed.DeviceTarget,
				async (session, token) =>
				{
					_ = await session.SendCommandAsync(Touch(allowedMarker), cancellationToken: token);
					return await session.SendCommandAsync(Touch(deniedMarker), cancellationToken: token);
				},
				testToken));

			// Assert
			Assert.True(await ExistsAsync(container, controlAllowed, testToken), "The control session did not run its first command.");
			Assert.True(await ExistsAsync(container, controlDenied, testToken), "The control session did not run its second command.");
			Assert.StartsWith(GATE_MESSAGE, refused.Message, StringComparison.Ordinal);
			Assert.True(await ExistsAsync(container, allowedMarker, testToken), "The command in front of the denied one did not run.");
			Assert.False(await ExistsAsync(container, deniedMarker, testToken), "The denied command ran.");
		}
		finally
		{
			await RemoveAsync(container, allowedMarker, deniedMarker, controlAllowed, controlDenied);
		}
	}

	#endregion

	#region Config push

	/// <summary>
	/// Verifies a configuration send: the whole list is checked before the first line is written, so a denied line at the end of the list is refused and none of the lines was written, the allowed line in front of it
	/// included. The control, with a list that denies something else, writes both.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_WhenTheListDeniesALine_WritesNoLineOfTheList()
	{
		// Arrange
		(SshTarget target, IContainer container) = await fixture.RequireContainerAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		string allowedMarker = Marker();
		string deniedMarker = Marker();
		string controlAllowed = Marker();
		string controlDenied = Marker();

		try
		{
			using TargetClient control = Governed(target, UNRELATED_ENTRY, elevate: true);
			using TargetClient governed = Governed(target, Touch(deniedMarker), elevate: true);

			// Act
			_ = await control.Client.SendConfigAsync(control.DeviceTarget, [Touch(controlAllowed), Touch(controlDenied)], new ConfigOptions { ErrorPattern = string.Empty }, testToken);
			DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(
				() => governed.Client.SendConfigAsync(governed.DeviceTarget, [Touch(allowedMarker), Touch(deniedMarker)], new ConfigOptions { ErrorPattern = string.Empty }, testToken));

			// Assert
			Assert.True(await ExistsAsync(container, controlAllowed, testToken), "The control send did not write its first line.");
			Assert.True(await ExistsAsync(container, controlDenied, testToken), "The control send did not write its second line.");
			Assert.Equal(PREFLIGHT_MESSAGE, refused.Message);
			Assert.False(await ExistsAsync(container, allowedMarker, testToken), "A line of a refused send was written.");
			Assert.False(await ExistsAsync(container, deniedMarker, testToken), "The denied line was written.");
		}
		finally
		{
			await RemoveAsync(container, allowedMarker, deniedMarker, controlAllowed, controlDenied);
		}
	}

	#endregion
}
