// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The part of <see cref="AuthMatrixTests"/> with the row of the lockout guard: the refusals of the password that the server counts and the attempt that the guard keeps from the server.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AuthMatrixTests
{
	#region Lockout guard

	/// <summary>
	/// Verifies the lockout guard against a real server: with the defaults (three refusals), the first three attempts with a password the server refuses each reach the server (the log of <c>sshd</c> holds one connection and
	/// one failed password for each) and end as device refusals, and the fourth attempt is refused by the guard, with the fixed text that names no secret, without a new connection: the log of the server holds no connection
	/// and no failed password for it. The control is a client with the right password and no guard, which logs in to the same account afterwards, so the refusal is the guard's and not the server's.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task LockoutGuard_AfterThreeRefusedPasswords_RefusesTheFourthAttemptWithoutAConnection()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		const string WRONG = "nt-lab-wrong-password-1";

		try
		{
			await lab.ApplySshdConfigAsync(["LogLevel VERBOSE"], testToken);
			using TargetClient guarded = TargetClient.Create(lab.Target, options => options.Password = WRONG, builder => builder.ConfigureGovernance(governance => governance.AddLockoutGuard()));
			using TargetClient unguarded = TargetClient.Create(lab.Target);
			await lab.SyncLogAsync(testToken);
			int failedBefore = await lab.CountLogAsync("Failed password for", testToken);
			int connectionsBefore = await lab.CountLogAsync("Connection from ", testToken);

			// Act
			List<DeviceAuthenticationException> refusals = [];
			for (int attempt = 0; attempt < 3; attempt++)
			{
				refusals.Add(await Assert.ThrowsAsync<DeviceAuthenticationException>(() => guarded.Client.SendCommandAsync(guarded.DeviceTarget, "id -un", cancellationToken: testToken)));

				// Each attempt reached the server: its own failed password is in the log before the next attempt is made.
				_ = await lab.WaitForLogCountAsync("Failed password for", failedBefore + attempt + 1, testToken);
			}

			int failedAfterThree = await lab.WaitForLogCountAsync("Failed password for", failedBefore + 3, testToken);
			await lab.SyncLogAsync(testToken);
			int connectionsAfterThree = await lab.CountLogAsync("Connection from ", testToken);
			DeviceAuthenticationException locked = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => guarded.Client.SendCommandAsync(guarded.DeviceTarget, "id -un", cancellationToken: testToken));
			await lab.SyncLogAsync(testToken);
			int failedAfterFourth = await lab.CountLogAsync("Failed password for", testToken);
			int connectionsAfterFourth = await lab.CountLogAsync("Connection from ", testToken);
			CommandResult control = await unguarded.Client.SendCommandAsync(unguarded.DeviceTarget, "id -un", cancellationToken: testToken);

			// Assert
			Assert.All(refusals, static refusal => Assert.True(refusal.IsDeviceRefusal));
			Assert.All(refusals, static refusal => Assert.NotEqual(NetTillerFailureKind.LockoutGuard, refusal.FailureKind));
			Assert.Equal(failedBefore + 3, failedAfterThree);
			Assert.Equal(connectionsBefore + 3 + 1, connectionsAfterThree);
			Assert.Equal(NetTillerFailureKind.LockoutGuard, locked.FailureKind);
			Assert.False(locked.IsDeviceRefusal);
			Assert.Equal("The connection was refused by a connection guard to protect the account from a lockout (reason code: lockout.active). The device was not contacted.", locked.Message);
			Assert.DoesNotContain(WRONG, locked.ToString(), StringComparison.Ordinal);
			Assert.Equal(failedAfterThree, failedAfterFourth);
			Assert.Equal(connectionsAfterThree + 1, connectionsAfterFourth);
			Assert.Equal(SshLabScripts.USER, control.Output.Trim());
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion
}
