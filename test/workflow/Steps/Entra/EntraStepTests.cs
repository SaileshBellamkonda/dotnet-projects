// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>The steps against recorded shapes of Microsoft Graph.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntraStepTests
{
	private const string ERROR = """{"error":{"code":"Request_BadRequest","message":"One or more added object references already exist"}}""";

	private static GraphAnswer Ok(string body) => new(200, body);

	[Fact]
	public async Task GetUser_ReturnsAUserOfAnAllowedDomain()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static _ => Ok(EntraStepsHost.User());

		EntraUserResultV1 result = await host.GetAsync();

		Assert.True(result.Found);
		Assert.Equal((EntraStepsHost.ID, "IT", true), (result.User!.Id, result.User.Department, result.User.AccountEnabled));
		GraphRequest request = Assert.Single(host.Graph.Requests);
		Assert.StartsWith("/v1.0/users/ann%40example.com?$select=", request.Path, StringComparison.Ordinal);
		Assert.Contains("Bearer " + EntraStepsHost.TOKEN, request.Head, StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetUser_ThatIsNotThere_SaysSo()
	{
		using EntraStepsHost host = new();

		Assert.False((await host.GetAsync()).Found);
	}

	[Theory]
	[InlineData("Get")]
	[InlineData("Enable")]
	[InlineData("Update")]
	[InlineData("Add")]
	[InlineData("Remove")]
	[InlineData("Revoke")]
	public async Task AnIdOfAUserOfAnotherDomain_IsRefused_AndNothingIsWritten(string step)
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static _ => Ok(EntraStepsHost.User("boss@evil.com"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => step switch
		{
			"Get" => host.GetAsync(EntraStepsHost.ID),
			"Enable" => host.EnableAsync(false, EntraStepsHost.ID),
			"Update" => host.UpdateAsync(EntraStepsHost.ID, ("department", "x")),
			"Add" => host.AddAsync(user: EntraStepsHost.ID),
			"Remove" => host.RemoveAsync(user: EntraStepsHost.ID),
			_ => host.RevokeAsync(EntraStepsHost.ID),
		});

		Assert.Contains("AllowedUserDomains", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("boss", failure.Message, StringComparison.Ordinal);
		Assert.Equal("GET", Assert.Single(host.Graph.Requests).Method);
	}

	[Fact]
	public async Task FindUsers_EscapesTheValue_FollowsPages_AndLeavesOtherDomainsOut()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = request => request.Path.Contains("skiptoken", StringComparison.Ordinal)
			? Ok($$"""{"value":[{{EntraStepsHost.User("bob@example.com")}}]}""")
			: Ok($$"""{"value":[{{EntraStepsHost.User()}},{{EntraStepsHost.User("eve@evil.com")}}],"@odata.nextLink":"{{host.Graph.Address}}users?$skiptoken=abc"}""");

		EntraFindUsersResultV1 result = await host.FindAsync("O'Brien & co", startsWith: true);

		Assert.Equal(["ann@example.com", "bob@example.com"], result.Users.Select(static user => user.UserPrincipalName));
		Assert.False(result.Truncated);
		string first = host.Graph.Requests.First().Path;
		Assert.Contains("$filter=" + Uri.EscapeDataString("startswith(displayName,'O''Brien & co')"), first, StringComparison.Ordinal);
		Assert.Equal(2, host.Graph.Requests.Count);
	}

	[Fact]
	public async Task FindUsers_StopsAtTheLimit()
	{
		using EntraStepsHost host = new(static options => options.MaxResults = 1);
		host.Graph.Answer = static _ => Ok($$"""{"value":[{{EntraStepsHost.User()}},{{EntraStepsHost.User("bob@example.com")}}]}""");

		EntraFindUsersResultV1 result = await host.FindAsync("A");

		Assert.True(result.Truncated);
		Assert.Single(result.Users);
	}

	[Fact]
	public async Task FindUsers_DoesNotFollowALinkElsewhere()
	{
		using EntraStepsHost host = new();
		using FakeGraph other = new();
		host.Graph.Answer = _ => Ok($$"""{"value":[],"@odata.nextLink":"{{other.Address}}users"}""");

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.FindAsync("A"));

		Assert.Empty(other.Requests);
	}

	[Fact]
	public async Task CreateUser_SetsARandomPassword_ThatNothingHolds()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Method == "POST"
			? new GraphAnswer(201, EntraStepsHost.User())
			: new GraphAnswer(404, """{"error":{"code":"Request_ResourceNotFound","message":"none"}}""");

		EntraWriteResultV1 first = await host.CreateAsync(EntraStepsHost.UPN, ("department", "IT"));
		_ = await host.CreateAsync(EntraStepsHost.UPN);

		Assert.Equal((EntraStepsHost.ID, true), (first.UserId, first.Changed));
		GraphRequest[] posts = [.. host.Graph.Requests.Where(static request => request.Method == "POST")];
		Assert.Equal(2, posts.Length);
		using JsonDocument withDepartment = JsonDocument.Parse(posts[0].Body);
		using JsonDocument without = JsonDocument.Parse(posts[1].Body);
		Assert.Equal("IT", withDepartment.RootElement.GetProperty("department").GetString());
		Assert.False(without.RootElement.TryGetProperty("department", out _));
		string[] passwords = [.. new[] { withDepartment, without }.Select(static body =>
		{
			Assert.True(body.RootElement.GetProperty("passwordProfile").GetProperty("forceChangePasswordNextSignIn").GetBoolean());
			return body.RootElement.GetProperty("passwordProfile").GetProperty("password").GetString()!;
		})];
		Assert.Equal(2, passwords.Distinct().Count());
		Assert.All(passwords, static password => Assert.True(password.Length >= 24));
		string said = JsonSerializer.Serialize(first) + string.Join('\n', host.Log.Entries);
		Assert.DoesNotContain(passwords[0], said, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CreateUser_ThatIsAlreadyThere_Succeeds_WhenItIsEqual()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static _ => Ok(EntraStepsHost.User());

		Assert.False((await host.CreateAsync(EntraStepsHost.UPN, ("department", "IT"))).Changed);
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.CreateAsync(EntraStepsHost.UPN, ("department", "HR")));

		Assert.Contains("exists", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(host.Graph.Requests, static request => request.Method != "GET");
	}

	[Fact]
	public async Task ARefusalThatRepeatsThePasswordOrTheToken_ShowsNeither()
	{
		using EntraStepsHost host = new();
		string password = string.Empty;
		host.Graph.Answer = request =>
		{
			if (request.Method != "POST")
			{
				return new GraphAnswer(404);
			}

			using JsonDocument body = JsonDocument.Parse(request.Body);
			password = body.RootElement.GetProperty("passwordProfile").GetProperty("password").GetString()!;
			string message = JsonSerializer.Serialize($"bad {password} and {EntraStepsHost.TOKEN}");
			return new GraphAnswer(400, $$$"""{"error":{"code":"Bad","message":{{{message}}}}}""", $"request-id: {EntraStepsHost.TOKEN}");
		};

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.CreateAsync());

		string said = failure + string.Join('\n', host.Log.Entries);
		Assert.Contains("[redacted]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(EntraStepsHost.TOKEN, said, StringComparison.Ordinal);
		Assert.DoesNotContain(password, said, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
	}

	[Fact]
	public async Task TheTokenInAUser_IsNotReturned()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static _ => Ok(EntraStepsHost.User(department: EntraStepsHost.TOKEN));

		Assert.Equal("[redacted]", (await host.GetAsync()).User!.Department);
	}

	[Fact]
	public async Task UpdateUser_PatchesOnlyWhenSomethingDiffers()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Method == "PATCH" ? new GraphAnswer(204) : Ok(EntraStepsHost.User());

		Assert.False((await host.UpdateAsync(EntraStepsHost.UPN, ("department", "IT"), ("businessPhones", Array.Empty<string>()))).Changed);
		Assert.True((await host.UpdateAsync(EntraStepsHost.UPN, ("department", "HR"))).Changed);

		GraphRequest patch = host.Graph.Requests.Single(static request => request.Method == "PATCH");
		Assert.Equal("/v1.0/users/" + EntraStepsHost.ID, patch.Path);
		Assert.Equal("""{"department":"HR"}""", patch.Body);
	}

	[Fact]
	public async Task SetAccountEnabled_ChangesOnce()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Method == "PATCH" ? new GraphAnswer(204) : Ok(EntraStepsHost.User());

		Assert.False((await host.EnableAsync(true)).Changed);
		Assert.True((await host.EnableAsync(false)).Changed);
		Assert.Equal("""{"accountEnabled":false}""", host.Graph.Requests.Single(static request => request.Method == "PATCH").Body);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Membership_SucceedsWhenTheWantedStateHolds(bool add)
	{
		using EntraStepsHost host = new();
		bool member = !add;
		host.Graph.Answer = request =>
		{
			if (request.Path.Contains("/memberOf", StringComparison.Ordinal))
			{
				return Ok(member ? $$"""{"value":[{"id":"{{EntraStepsHost.GROUP}}"}]}""" : """{"value":[]}""");
			}

			if (request.Method == "GET")
			{
				return Ok(EntraStepsHost.User());
			}

			bool already = member == add;
			member = add;
			return already ? new GraphAnswer(add ? 400 : 404, ERROR) : new GraphAnswer(204);
		};

		Assert.True((await (add ? host.AddAsync() : host.RemoveAsync()).ConfigureAwait(true)).Changed);
		Assert.False((await (add ? host.AddAsync() : host.RemoveAsync()).ConfigureAwait(true)).Changed);

		GraphRequest write = host.Graph.Requests.First(static request => request.Method != "GET");
		if (add)
		{
			Assert.Equal(("POST", $"/v1.0/groups/{EntraStepsHost.GROUP}/members/$ref"), (write.Method, write.Path));
			Assert.Contains(host.Graph.Address + "directoryObjects/" + EntraStepsHost.ID, write.Body.Replace("\\/", "/", StringComparison.Ordinal), StringComparison.Ordinal);
		}
		else
		{
			Assert.Equal(("DELETE", $"/v1.0/groups/{EntraStepsHost.GROUP}/members/{EntraStepsHost.ID}/$ref"), (write.Method, write.Path));
		}
	}

	[Fact]
	public async Task Membership_ThatCannotBeChanged_FailsWithTheAnswer()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Path.Contains("/memberOf", StringComparison.Ordinal)
			? Ok("""{"value":[]}""")
			: request.Method == "GET" ? Ok(EntraStepsHost.User()) : new GraphAnswer(403, """{"error":{"code":"Authorization_RequestDenied","message":"Insufficient privileges"}}""");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.AddAsync());

		Assert.Contains("403", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Insufficient privileges", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RevokeSignInSessions_Posts()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Method == "POST" ? Ok("""{"value":true}""") : Ok(EntraStepsHost.User());

		Assert.True((await host.RevokeAsync()).Changed);
		Assert.Equal($"/v1.0/users/{EntraStepsHost.ID}/revokeSignInSessions", host.Graph.Requests.Last().Path);
	}

	[Fact]
	public async Task AServiceKey_OwnsItsStepNames()
	{
		using EntraStepsHost host = new(serviceKey: "hr");
		host.Graph.Answer = static _ => Ok(EntraStepsHost.User());

		Assert.True((await host.GetAsync()).Found);
	}

	[Theory]
	[InlineData(400)]
	[InlineData(403)]
	public async Task RemoveGroupMember_ThatIsRefused_Fails_AlthoughNoMembershipIsSeen(int status)
	{
		// The same answer as for a membership that the application may not see
		using EntraStepsHost host = new();
		host.Graph.Answer = request => request.Path.Contains("/memberOf", StringComparison.Ordinal)
			? Ok("""{"value":[]}""")
			: request.Method == "GET" ? Ok(EntraStepsHost.User()) : new GraphAnswer(status, ERROR);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RemoveAsync());

		Assert.Contains(status.ToString(CultureInfo.InvariantCulture), failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("bob_other.org#EXT#@example.com")]
	[InlineData("bob_other.org#ext#@example.com")]
	public async Task AGuest_IsRefused_UnlessGuestsAreAllowed(string guest)
	{
		using EntraStepsHost refusing = new();
		refusing.Graph.Answer = _ => Ok(EntraStepsHost.User(guest));
		using EntraStepsHost allowing = new(static options => options.AllowGuests = true);
		allowing.Graph.Answer = _ => Ok(EntraStepsHost.User(guest));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => refusing.GetAsync(guest));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => refusing.CreateAsync(guest));
		Assert.Empty(refusing.Graph.Requests);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => refusing.EnableAsync(false, EntraStepsHost.ID));
		Assert.Equal("GET", Assert.Single(refusing.Graph.Requests).Method);
		Assert.True((await allowing.GetAsync(guest)).Found);
	}

	[Fact]
	public async Task FindUsers_LeavesGuestsOut()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static _ => Ok($$"""{"value":[{{EntraStepsHost.User()}},{{EntraStepsHost.User("bob_other.org#EXT#@example.com")}}]}""");

		Assert.Equal(EntraStepsHost.UPN, Assert.Single((await host.FindAsync("A")).Users).UserPrincipalName);
	}
}
