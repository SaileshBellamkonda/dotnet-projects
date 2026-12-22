// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>What a server reports about a session on its own (RFC 8308 section 3.4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class SessionControlTests
{
	private const string ELEVATION = "elevation";

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONN-038")]
	public async Task Elevation_IsReportedOnlyToAClientThatAsked(bool asked)
	{
		(string Name, string Value)? extension = asked ? (ELEVATION, "y") : null;
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ElevationPerformed = true }, peerExtension: extension);

		if (asked)
		{
			PeerDataReader report = await peer.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
			Assert.Equal(ELEVATION, report.ReadText());
			Assert.False(report.ReadBoolean());
			Assert.True(report.ReadBoolean());
		}

		await peer.ExpectSilenceAsync();
	}
}
