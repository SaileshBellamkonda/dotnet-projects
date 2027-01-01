// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Api.Client;

using Refit;

namespace GoldBull.OpsRotaPlus.ApiClientCli;

/// <summary>The commands.</summary>
internal static class Cli
{
	private const int DONE = 0;

	private const int REFUSED = 1;

	private const int WRONG = 2;

	private const string USAGE = """
		Usage:
		  oncall                                              who is on call in each assignment group
		  alerts                                              the alerts that are not resolved
		  open <group-id> <dedup-key> <severity> <title>      opens an alert; severity is Low, Medium, High or Critical
		  ack <alert-id>                                      acknowledges an alert
		  resolve <alert-id>                                  resolves an alert
		""";

	/// <summary>Runs one command.</summary>
	/// <param name="args">The command and its arguments.</param>
	/// <param name="url">The address of the host.</param>
	/// <param name="token">The access token for it.</param>
	/// <param name="output">Where results go.</param>
	/// <param name="error">Where refusals and usage go.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the exit code: 0 done, 1 refused by the host or not reached, 2 a wrong command line or setting.</returns>
	public static async Task<int> RunAsync(
		string[] args, string? url, string? token, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
		{
			return await WrongAsync("Set Sample__Url to the address of your host, such as https://rota.example.com.").ConfigureAwait(false);
		}

		// A token sent in clear text can be read on the way.
		if (address.Scheme != Uri.UriSchemeHttps && !address.IsLoopback)
		{
			return await WrongAsync("Sample__Url must be an https address; http is accepted for this machine only.").ConfigureAwait(false);
		}

		if (string.IsNullOrWhiteSpace(token))
		{
			return await WrongAsync("Set Sample__Token to an access token of your host.").ConfigureAwait(false);
		}

		using HttpClient http = new() { BaseAddress = address };
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		IOpsRotaPlusApiClient api = OpsRotaPlusApiClientFactory.Create(http);

		Func<Task>? command = args switch
		{
			["oncall"] => () => ShowOnCallAsync(api, output, cancellationToken),
			["alerts"] => () => ShowAlertsAsync(api, output, cancellationToken),
			["open", string group, string dedupKey, string severity, string title] =>
				() => OpenAsync(api, output, group, dedupKey, severity, title, cancellationToken),
			["ack", string id] when Guid.TryParse(id, out Guid alert) => () => AcknowledgeAsync(api, output, alert, cancellationToken),
			["resolve", string id] when Guid.TryParse(id, out Guid alert) => () => ResolveAsync(api, output, alert, cancellationToken),
			_ => null,
		};

		if (command is null)
		{
			return await WrongAsync(USAGE).ConfigureAwait(false);
		}

		try
		{
			await command().ConfigureAwait(false);
			return DONE;
		}
		catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
		{
			await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return REFUSED;
		}

		async Task<int> WrongAsync(string message)
		{
			await error.WriteLineAsync(message).ConfigureAwait(false);
			return WRONG;
		}
	}

	private static async Task ShowOnCallAsync(IOpsRotaPlusApiClient api, TextWriter output, CancellationToken cancellationToken)
	{
		using ApiResponse<ListResponse<OnCallResponse>> onCall = await api.ListOnCallAsync(take: 100, cancellationToken: cancellationToken).ConfigureAwait(false);
		using ApiResponse<ListResponse<AssignmentGroupResponse>> groups = await api.ListAssignmentGroupsAsync(take: 100, cancellationToken: cancellationToken).ConfigureAwait(false);
		using ApiResponse<ListResponse<UserResponse>> users = await api.ListUsersAsync(take: 100, cancellationToken: cancellationToken).ConfigureAwait(false);

		Dictionary<Guid, string> groupNames = Content(groups).Items.ToDictionary(static group => group.Id, static group => group.GroupName);
		Dictionary<Guid, string> userNames = Content(users).Items.ToDictionary(static user => user.Id, static user => user.FullName ?? user.UserId);

		if (Content(onCall).Items.Count == 0)
		{
			await output.WriteLineAsync("Nobody is on call.").ConfigureAwait(false);
		}

		foreach (IGrouping<Guid, OnCallResponse> group in Content(onCall).Items.GroupBy(static entry => entry.AssignmentGroupId))
		{
			IEnumerable<string> names = group.Select(entry => userNames.GetValueOrDefault(entry.UserId, entry.UserId.ToString()));
			await output.WriteLineAsync($"{groupNames.GetValueOrDefault(group.Key, group.Key.ToString())}: {string.Join(", ", names)}").ConfigureAwait(false);
		}
	}

	private static async Task ShowAlertsAsync(IOpsRotaPlusApiClient api, TextWriter output, CancellationToken cancellationToken)
	{
		int shown = 0;
		string? next = null;
		do
		{
			using ApiResponse<AlertPageResponse> page = await api.ListAlertsAsync(
				status: ["Open", "Acknowledged"], continuationToken: next, cancellationToken: cancellationToken).ConfigureAwait(false);

			foreach (AlertResponse alert in Content(page).Alerts)
			{
				shown++;
				string title = alert.Data["title"]?.ToString() ?? string.Empty;
				await output.WriteLineAsync($"{alert.Id}  {alert.Severity}  {alert.Status}  {alert.DedupKey}  {title}").ConfigureAwait(false);
			}

			next = Content(page).ContinuationToken;
		}
		while (next is not null);

		if (shown == 0)
		{
			await output.WriteLineAsync("No alert is open.").ConfigureAwait(false);
		}
	}

	private static async Task OpenAsync(
		IOpsRotaPlusApiClient api, TextWriter output, string group, string dedupKey, string severity, string title, CancellationToken cancellationToken)
	{
		using ApiResponse<ListResponse<AssignmentGroupResponse>> groups = await api.ListAssignmentGroupsAsync(take: 100, cancellationToken: cancellationToken).ConfigureAwait(false);
		AssignmentGroupResponse found = Content(groups).Items.FirstOrDefault(candidate => candidate.GroupId == group)
			?? throw new InvalidOperationException($"No assignment group has the id '{group}'.");

		using ApiResponse<OpenAlertResponse> opened = await api.OpenAlertAsync(
			new OpenAlertRequest { AssignmentGroupId = found.Id, DedupKey = dedupKey, Severity = severity, Data = new JsonObject { ["title"] = title } },
			cancellationToken).ConfigureAwait(false);

		OpenAlertResponse answer = Content(opened);
		await output.WriteLineAsync($"{(answer.Created ? "Opened" : "Already open")}: {answer.Alert.Id}").ConfigureAwait(false);
	}

	private static async Task AcknowledgeAsync(IOpsRotaPlusApiClient api, TextWriter output, Guid alert, CancellationToken cancellationToken)
	{
		using ApiResponse<AlertStatusChangeResponse> answer = await api.AcknowledgeAlertAsync(alert, cancellationToken).ConfigureAwait(false);
		await output.WriteLineAsync($"Acknowledged; it was {Content(answer).PreviousStatus}.").ConfigureAwait(false);
	}

	private static async Task ResolveAsync(IOpsRotaPlusApiClient api, TextWriter output, Guid alert, CancellationToken cancellationToken)
	{
		using ApiResponse<AlertStatusChangeResponse> answer = await api.ResolveAlertAsync(alert, cancellationToken).ConfigureAwait(false);
		await output.WriteLineAsync($"Resolved; it was {Content(answer).PreviousStatus}.").ConfigureAwait(false);
	}

	// The client answers a refused request with its status and does not throw.
	private static T Content<T>(ApiResponse<T> response)
		where T : class
		=> response.IsSuccessStatusCode && response.Content is { } content
			? content
			: throw new InvalidOperationException(response.StatusCode is { } status
				? $"The host answered {(int)status} {status}."
				: $"The host was not reached: {response.Error?.InnerException?.Message}");
}
