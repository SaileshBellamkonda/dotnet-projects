// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// One person through both channels: the token of a REST caller and the Teams identity a mapper looks up. With the approver
/// id made of <c>tid</c> and <c>oid</c> both record the same, without anything resting on the subject of the sign-in or on
/// what <c>aadObjectId</c> is: the mapper here looks the person up in a table.
/// </summary>
public sealed partial class TeamsChatCallbackTests
{
	private const string DIRECTORY = "9188040d-6c67-4c5b-b112-36a304b66dad";
	private const string PERSON = "00000000-0000-0000-66f3-3332eca7ea81";

	[Fact]
	public async Task OnePersonOverRestAndFromTeams_IsRecordedAlike()
	{
		using ChatTestHost host = PeopleHost();
		string overRest = host.Store.Open(ChatTestHost.OPERATIONS);
		string fromTeams = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage rest = await DecideOverRestAsync(host, overRest, "a-subject-of-this-api", ("tid", DIRECTORY), ("oid", PERSON)).ConfigureAwait(true);
		_ = await AnswerAsync(host, Invoke(fromTeams)).ConfigureAwait(true);

		Assert.True(rest.IsSuccessStatusCode, rest.StatusCode.ToString());
		Assert.Equal(DIRECTORY + "/" + PERSON, (await host.Store.ReadAsync(overRest).ConfigureAwait(true)).DecidedBy);
		Assert.Equal(DIRECTORY + "/" + PERSON, (await host.Store.ReadAsync(fromTeams).ConfigureAwait(true)).DecidedBy);
	}

	[Theory]
	[InlineData("a claim is missing")]
	[InlineData("an application")]
	[InlineData("an application without idtyp")]
	public async Task ATokenThatNamesNoPerson_DecidesNothing(string what)
	{
		using ChatTestHost host = PeopleHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		(string, string)[] claims = what switch
		{
			"a claim is missing" => [("tid", DIRECTORY)],
			"an application" => [("tid", DIRECTORY), ("oid", PERSON), ("idtyp", "app")],
			_ => [("tid", DIRECTORY), ("oid", PERSON), ("azp", "a-client")],
		};

		// The token of an application has roles and no scp; the last case is one that nothing else tells from a person's.
		using HttpResponseMessage response = await DecideOverRestAsync(
			host, approvalId, "a-service-principal", claims, what == "an application without idtyp" ? "scope" : "scp").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		await AssertPendingAsync(host, approvalId).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("a claim is missing")]
	[InlineData("a required claim is missing")]
	public async Task AMappedUserWithoutTheClaims_IsNotLinked(string what)
	{
		using ChatTestHost host = PeopleHost();
		Claim[] claims = what == "a claim is missing"
			? [new("tid", DIRECTORY), new("scp", WorkflowApiPolicies.APPROVALS_DECIDE)]
			: [new("tid", DIRECTORY), new("oid", PERSON)];
		host.Mapper.Look = _ => ChatTestHost.Person(claims: claims);
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		JsonNode answer = await AnswerAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		AssertSaid(answer, "not linked");
		await AssertPendingAsync(host, approvalId).ConfigureAwait(true);
	}

	private static ChatTestHost PeopleHost()
	{
		ChatTestHost host = TeamsHost();
		host.Authentication = static authentication =>
		{
			authentication.ApproverIdClaimTypes = ["tid", "oid"];
			authentication.RequiredUserClaimTypes = ["scp"];
		};

		// The table of a host: the tenant and user id of a chat to the claims of that person.
		Dictionary<(string Tenant, string User), (string Tid, string Oid)> people = new() { [(ChatTestHost.TENANT, ChatTestHost.USER)] = (DIRECTORY, PERSON) };
		host.Mapper.Look = identity => people.TryGetValue((identity.TenantId, identity.UserId), out (string Tid, string Oid) person)
			? ChatTestHost.Person(subject: null, claims: [new("tid", person.Tid), new("oid", person.Oid), new("scp", WorkflowApiPolicies.APPROVALS_DECIDE)])
			: null;
		return host;
	}

	private static Task<HttpResponseMessage> DecideOverRestAsync(ChatTestHost host, string approvalId, string subject, params (string Type, string Value)[] claims)
		=> DecideOverRestAsync(host, approvalId, subject, claims, "scp");

	private static async Task<HttpResponseMessage> DecideOverRestAsync(ChatTestHost host, string approvalId, string subject, (string Type, string Value)[] claims, string scopeClaimType)
	{
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateToken(
			host.SigningKey,
			ChatTestHost.ISSUER,
			ChatTestHost.AUDIENCE,
			[WorkflowApiPolicies.APPROVALS_DECIDE],
			scopeClaimType: scopeClaimType,
			subject: subject,
			claims: claims.Select(static claim => new Claim(claim.Type, claim.Value))));
		using StringContent body = new("""{"decision":"Approve"}""", Encoding.UTF8, "application/json");
		return await http.PostAsync(new Uri($"/v1/api/{ChatTestHost.HUB}/approvals/{approvalId}/decision", UriKind.Relative), body, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}
}
