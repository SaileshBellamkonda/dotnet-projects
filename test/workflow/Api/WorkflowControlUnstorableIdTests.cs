// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves that the control routes answer <c>404</c> for an id no store can hold, instead of queueing a message the database
/// refuses, and still take every other id.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowControlUnstorableIdTests
{
	private static readonly string[] _routes = ["terminate", "suspend", "resume", "rewind"];

	/// <summary>Gets each control route with each kind of id the database refuses, as the address spells it.</summary>
	public static TheoryData<string, string> UnstorableIds => Combine(
		"a.b",
		"a%2Fb",
		"a%5Cb",
		"a%25b",
		"a%01b",
		"a%0Ab",
		"a%7Fb",
		"a%C2%85b",
		new string('a', 256));

	/// <summary>Gets each control route with ids the instance id rule refuses and the database takes, and ids at its limits.</summary>
	public static TheoryData<string, string> StorableIds => Combine(
		"a%20b",
		"a%3Fb",
		"a%23b",
		"@counter@k",
		new string('a', 255));

	[Theory]
	[MemberData(nameof(UnstorableIds))]
	public async Task ControlOperation_OnAnIdTheStoreCannotHold_Is404_AndSendsNothing(string route, string id)
	{
		(HttpStatusCode status, List<string> calls) = await PostAsync(route, id).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, status);
		Assert.Empty(calls);
	}

	[Theory]
	[MemberData(nameof(StorableIds))]
	public async Task ControlOperation_OnAnIdTheStoreCanHold_ReachesTheClient(string route, string id)
	{
		(HttpStatusCode status, List<string> calls) = await PostAsync(route, id).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, status);
		Assert.Equal($"{route}:{Uri.UnescapeDataString(id)}:because", Assert.Single(calls));
	}

	private static TheoryData<string, string> Combine(params string[] ids)
	{
		TheoryData<string, string> data = [];
		foreach (string route in _routes)
		{
			foreach (string id in ids)
			{
				data.Add(route, id);
			}
		}

		return data;
	}

	private static async Task<(HttpStatusCode Status, List<string> Calls)> PostAsync(string route, string id)
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		// A rewind reads the instance first, so the hub needs a store that answers.
		WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), client);
		await using ConfiguredAsyncDisposable hostRelease = host.ConfigureAwait(true);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/workflows/{id}/{route}", UriKind.Relative),
			new { reason = "because" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		return (response.StatusCode, client.Calls);
	}
}
