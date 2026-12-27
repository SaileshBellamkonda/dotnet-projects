// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

public sealed partial class HostileNetworkTests
{
	[Fact]
	[Trait("Case", "TC-SEPARATION-107")]
	public async Task AnswerToNoRequest_IsAViolation()
	{
		await LoginAsync();

		await SendAsync(new SshMonitorGlobalReply { RequestId = 1, Outcome = (byte)SshMonitorGlobalOutcome.Answered, Succeeded = true });

		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.GlobalReply);
	}
}
