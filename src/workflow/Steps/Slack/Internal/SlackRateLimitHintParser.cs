// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Reads how long Slack asks to wait after a request it refused for its rate.</summary>
internal sealed class SlackRateLimitHintParser : IRateLimitHintParser
{
	/// <inheritdoc />
	public string ConnectionType => SlackConnectionType.NAME;

	/// <inheritdoc />
	public bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay)
		=> throw new NotImplementedException();
}
