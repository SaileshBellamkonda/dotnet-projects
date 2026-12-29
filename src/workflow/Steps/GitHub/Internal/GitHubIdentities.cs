// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Who a connection is, which decides the items whose markers count.</summary>
/// <param name="UserId">The id of the account of a token, or 0 for an app.</param>
/// <param name="Login">The name of the account, for an app that of its bot.</param>
/// <param name="AppId">The id of the app, or <see langword="null"/> for a token of an account.</param>
internal sealed record GitHubIdentity(long UserId, string Login, long? AppId)
{
	private const string BOT = "Bot";

	/// <summary>Gets the account that GitHub can narrow a list of issues to, or <see langword="null"/> for an app.</summary>
	public string? Creator => AppId is null ? Login : null;

	/// <summary>Whether the connection made an item.</summary>
	/// <param name="user">The account that GitHub names for the item.</param>
	/// <param name="app">The app that GitHub names for the item, if any.</param>
	/// <returns>
	/// For a token, whether the account is that of the token. For an app, whether a bot made the item through the app; an account that only
	/// authorized the app is no bot.
	/// </returns>
	public bool Owns(GitHubUserReply? user, GitHubAppReply? app)
		=> user is not null && (AppId is { } own
			? user.Type == BOT && (app?.Id == own || string.Equals(user.Login, Login, StringComparison.OrdinalIgnoreCase))
			: user.Id == UserId);
}

/// <summary>Asks GitHub once for each connection who it is.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="secrets">Reads the settings of a connection of a GitHub App.</param>
/// <param name="clock">Gives the time of the signed token of an app, or <see langword="null"/> for that of the system.</param>
/// <param name="logger">Where a failed request of an app is logged, if anywhere.</param>
/// <remarks>
/// A token answers <c>GET /user</c>. An installation token cannot, so the app is asked for itself with <c>GET /app</c>. A connection whose settings
/// change is asked again; a secret that changes behind the same reference is not seen until the host starts again.
/// </remarks>
internal sealed class GitHubIdentities(
	IConnectionSource source, IConnectionSecrets secrets, TimeProvider? clock = null, ILogger<GitHubAppAuthenticator>? logger = null)
{
	private readonly GitHubAppExchange _exchange = new(secrets, clock ?? TimeProvider.System, logger);

	private readonly ConcurrentDictionary<string, GitHubIdentity> _known = new(StringComparer.Ordinal);

	/// <summary>Gives who the connection of a call is.</summary>
	/// <param name="client">Sends the request of a token.</param>
	/// <param name="call">The step and its connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the identity.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub does not say who it is.</exception>
	public async Task<GitHubIdentity> GetAsync(GitHubClient client, GitHubCall call, CancellationToken cancellationToken)
	{
		string needed = $"{call.Step} through the connection '{call.Connection}' could not ask GitHub who it is, which an idempotency key needs. ";
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(call.Connection, call.StepName, cancellationToken).ConfigureAwait(false);
			string key = Fingerprint(connection);
			if (_known.TryGetValue(key, out GitHubIdentity? known))
			{
				return known;
			}

			GitHubIdentity identity = string.Equals(connection.GetOptional("Auth:Kind"), GitHubAppAuthenticator.KIND, StringComparison.OrdinalIgnoreCase)
				? await AppAsync(connection, cancellationToken).ConfigureAwait(false)
				: await UserAsync(client, call, cancellationToken).ConfigureAwait(false);
			return _known.GetOrAdd(key, identity);
		}
		catch (StepFailureException exception)
		{
			// The details keep the delay of a refusal for the rate
			throw new StepFailureException(needed + exception.Message, exception.FailureDetails);
		}
		catch (ConnectionException exception)
		{
			throw new StepFailureException(needed + exception.Message, exception);
		}
	}

	// A hash, so that no second copy of a setting that is a secret stays in memory
	private static string Fingerprint(ConnectionDefinition connection)
	{
		StringBuilder text = new();
		foreach (string part in connection.Settings
			.OrderBy(static setting => setting.Key, StringComparer.OrdinalIgnoreCase)
			.SelectMany(static setting => (string[])[setting.Key, setting.Value])
			.Prepend(connection.Name))
		{
			// Each part is preceded by its length, so that no two sets of parts read alike
			_ = text.Append(CultureInfo.InvariantCulture, $"{part.Length}:{part}");
		}

		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
	}

	private static async Task<GitHubIdentity> UserAsync(GitHubClient client, GitHubCall call, CancellationToken cancellationToken)
	{
		GitHubReply<GitHubUserReply> reply = await client.GetAsync(call, "user", GitHubJsonContext.Default.GitHubUserReply, cancellationToken)
			.ConfigureAwait(false);
		return reply.Body is { Id: > 0, Login: { Length: > 0 } login }
			? new GitHubIdentity(reply.Body.Id, login, AppId: null)
			: throw GitHubClient.NoResult(call);
	}

	private async Task<GitHubIdentity> AppAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		GitHubAppSettings settings = await _exchange.ReadSettingsAsync(connection, cancellationToken).ConfigureAwait(false);
		(long id, string slug) = await _exchange.ReadAppAsync(connection, settings, cancellationToken).ConfigureAwait(false);
		return new GitHubIdentity(UserId: 0, slug + "[bot]", id);
	}
}
