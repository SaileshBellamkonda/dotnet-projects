// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>One connection and the tokens of it, each handed out until a caller says that the service refused it.</summary>
internal sealed class FakeConnections(params string[] tokens) : IConnectionSource, IConnectionAccessTokenProvider
{
	public const string NAME = "mail-oauth";

	private int _current;

	/// <summary>Gets or sets the steps that may use the connection; empty admits every step.</summary>
	public IReadOnlyList<string> AllowedSteps { get; set; } = [];

	/// <summary>Gets the refused token of every request, <see langword="null"/> for a first one.</summary>
	public List<string?> Requests { get; } = [];

	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		=> ValueTask.FromResult(name == NAME ? new ConnectionDefinition { Name = name, Type = "smtp", AllowedSteps = AllowedSteps } : null);

	public ValueTask<ConnectionAccessToken> GetAsync(ConnectionDefinition connection, string? rejectedToken, CancellationToken cancellationToken)
	{
		Requests.Add(rejectedToken);
		if (rejectedToken == tokens[_current])
		{
			_current = Math.Min(_current + 1, tokens.Length - 1);
		}

		return ValueTask.FromResult(new ConnectionAccessToken(tokens[_current], DateTimeOffset.MaxValue));
	}
}
