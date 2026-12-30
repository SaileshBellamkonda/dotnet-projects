// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Azure.Core;

using GoldBull.Connections.Azure.Internal;

namespace GoldBull.Connections.Azure;

/// <summary>A credential of the test: it numbers the tokens of each credential and keeps the scopes asked for.</summary>
internal sealed class FakeCredential(int number, AzureCredentialSettingsSeen seen) : TokenCredential
{
	public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
		throw new NotSupportedException();

	public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
	{
		seen.Scopes.Enqueue(string.Join(' ', requestContext.Scopes));
		return seen.Failure is { } failure
			? throw failure
			: new(new AccessToken(seen.TokenPrefix + number.ToString(CultureInfo.InvariantCulture), DateTimeOffset.UtcNow.AddHours(1)));
	}
}

/// <summary>What the credentials of one test were made of and asked for.</summary>
internal sealed class AzureCredentialSettingsSeen
{
	private int _count;

	public ConcurrentQueue<AzureCredentialSettings> Made { get; } = new();

	public ConcurrentQueue<string> Scopes { get; } = new();

	public string TokenPrefix { get; init; } = "token-";

	public Exception? Failure { get; set; }

	public TokenCredential Make(AzureCredentialSettings settings)
	{
		Made.Enqueue(settings);
		return new FakeCredential(Interlocked.Increment(ref _count), this);
	}
}
