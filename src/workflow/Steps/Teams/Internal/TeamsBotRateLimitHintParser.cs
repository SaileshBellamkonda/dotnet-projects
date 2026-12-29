// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Reads how long the Bot Connector service asks to wait after a request it refused for its rate.</summary>
internal sealed class TeamsBotRateLimitHintParser : IRateLimitHintParser
{
	/// <inheritdoc />
	public string ConnectionType => TeamsConnectionTypes.BOT;

	/// <inheritdoc />
	public bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay)
		=> TeamsRateLimit.TryGetRetryDelay(response, now, out delay);
}
