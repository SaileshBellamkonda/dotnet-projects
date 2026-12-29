// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>The input of <c>Slack/FindUser</c>.</summary>
/// <param name="Connection">The name of a <c>slack</c> connection.</param>
/// <param name="Email">The e-mail address of the user.</param>
public sealed record SlackFindUserRequestV1(
	[ConnectionName("slack")] string Connection,
	string Email) : BaseInput;
