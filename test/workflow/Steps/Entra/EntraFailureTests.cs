// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>What the steps make of answers that are refusals or are not as documented, and of requests with values they cannot take.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntraFailureTests
{
	private static readonly int[] _numbers = [1];
	private const string DENIED = """{"error":{"code":"Authorization_RequestDenied","message":"Insufficient privileges"}}""";

	private static Task Run(EntraStepsHost host, string step) => step switch
	{
		"Get" => host.GetAsync(),
		"Find" => host.FindAsync("a"),
		"Create" => host.CreateAsync(),
		"Update" => host.UpdateAsync(EntraStepsHost.UPN, ("department", "HR")),
		"Enable" => host.EnableAsync(false),
		"Add" => host.AddAsync(),
		"Remove" => host.RemoveAsync(),
		_ => host.RevokeAsync(),
	};

	private static async Task<StepFailureException> FailedAsync(Func<Task> run)
		=> await Assert.ThrowsAsync<StepFailureException>(run).ConfigureAwait(true);

	[Theory]
	[InlineData("Get")]
	[InlineData("Find")]
	[InlineData("Create")]
	[InlineData("Update")]
	[InlineData("Enable")]
	[InlineData("Add")]
	[InlineData("Remove")]
	[InlineData("Revoke")]
	public async Task ARefusedRead_FailsWithItsStatus(string step)
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static _ => new GraphAnswer(403, DENIED);

		StepFailureException failure = await FailedAsync(() => Run(host, step));

		Assert.Contains("403: Authorization_RequestDenied: Insufficient privileges", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Enable")]
	[InlineData("Revoke")]
	public async Task ARefusedWrite_FailsWithItsStatus(string step)
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Method == "GET" ? new GraphAnswer(200, EntraStepsHost.User()) : new GraphAnswer(403, "<html>");

		Assert.Contains("403", (await FailedAsync(() => Run(host, step))).Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Enable")]
	[InlineData("Add")]
	[InlineData("Remove")]
	[InlineData("Revoke")]
	public async Task AUserThatIsNotThere_CannotBeChanged(string step)
	{
		using EntraStepsHost host = new();

		Assert.Contains("does not exist", (await FailedAsync(() => Run(host, step))).Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARateLimit_IsATransientFailure_WithItsWait()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static _ => new GraphAnswer(429, DENIED, "Retry-After: 7");

		StepFailureException failure = await FailedAsync(() => host.GetAsync());

		Assert.Equal(FailureCategory.Transient, failure.FailureDetails!.Category);
		Assert.Equal("7", failure.FailureDetails.Properties![WorkflowFailureProperties.RETRY_AFTER_SECONDS]);
	}

	[Theory]
	[InlineData("Get", "[1]")]
	[InlineData("Get", "nonsense")]
	[InlineData("Find", """{"value":5}""")]
	public async Task AnAnswerThatIsNotAsDocumented_Fails(string step, string body)
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = _ => new GraphAnswer(200, body);

		_ = await FailedAsync(() => Run(host, step));
	}

	[Fact]
	public async Task AServerThatCannotBeReached_FailsWithTheConnection()
	{
		using EntraStepsHost host = new();
		host.Graph.Dispose();

		Assert.Contains("graph", (await FailedAsync(() => host.GetAsync())).Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("a\nb")]
	public async Task ASearchValueThatCannotBeTaken_IsRefused(string value)
	{
		using EntraStepsHost host = new();

		_ = await FailedAsync(() => host.FindAsync(value));

		Assert.Empty(host.Graph.Requests);
	}

	[Fact]
	public async Task ValuesAndNamesThatCannotBeTaken_AreRefused()
	{
		using EntraStepsHost host = new(static options =>
		{
			options.WritableProperties.Add("displayName");
			options.WritableProperties.Add("mailNickname");
		});

		_ = await FailedAsync(() => host.UpdateAsync());
		_ = await FailedAsync(() => host.UpdateAsync(EntraStepsHost.UPN, ("department", new string('a', 2000))));
		_ = await FailedAsync(() => host.UpdateAsync(EntraStepsHost.UPN, ("businessPhones", _numbers)));
		_ = await FailedAsync(() => host.UpdateAsync(EntraStepsHost.UPN, ("department", "a"), ("Department", "b")));
		_ = await FailedAsync(() => host.CreateAsync(EntraStepsHost.UPN, ("displayName", "x")));
		_ = await FailedAsync(() => host.Steps.CreateUserV1Async(
			new EntraCreateUserRequestV1("graph", EntraStepsHost.UPN, "Ann", "a n"), host.Context("Entra/CreateUser"), TestContext.Current.CancellationToken));

		Assert.Empty(host.Graph.Requests);
	}

	// A property that already holds the number or the truth is not written again, and another value is
	[Fact]
	public async Task UpdateUser_WithTheNumberOrTruthThatIsThere_ChangesNothing()
	{
		using EntraStepsHost host = new(static options =>
		{
			options.WritableProperties.Add("officeNumber");
			options.WritableProperties.Add("showInAddressList");
		});
		string user = EntraStepsHost.User()[..^1] + ",\"officeNumber\":5,\"showInAddressList\":true}";
		host.Graph.Answer = request => request.Method == "PATCH" ? new GraphAnswer(204) : new GraphAnswer(200, user);

		Assert.False((await host.UpdateAsync(EntraStepsHost.UPN, ("officeNumber", 5), ("showInAddressList", true))).Changed);
		Assert.True((await host.UpdateAsync(EntraStepsHost.UPN, ("officeNumber", 6))).Changed);
		Assert.True((await host.UpdateAsync(EntraStepsHost.UPN, ("showInAddressList", false))).Changed);
	}

	[Fact]
	public async Task UpdateUser_ComparesNumbersTruthsAndNothing()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Method == "PATCH" ? new GraphAnswer(204) : new GraphAnswer(200, EntraStepsHost.User());

		Assert.False((await host.UpdateAsync(EntraStepsHost.UPN, ("department", "IT"), ("businessPhones", Array.Empty<string>()))).Changed);
		Assert.True((await host.UpdateAsync(EntraStepsHost.UPN, ("department", null))).Changed);
		Assert.True((await host.UpdateAsync(EntraStepsHost.UPN, ("department", 5))).Changed);
		Assert.True((await host.UpdateAsync(EntraStepsHost.UPN, ("department", true))).Changed);
	}

	[Fact]
	public async Task CreateUser_ThatAnotherCallMadeInBetween_Succeeds()
	{
		using EntraStepsHost host = new();
		bool made = false;
		host.Graph.Answer = request =>
		{
			if (request.Method == "POST")
			{
				made = true;
				return new GraphAnswer(400, DENIED);
			}

			return made ? new GraphAnswer(200, EntraStepsHost.User()) : new GraphAnswer(404);
		};

		Assert.False((await host.CreateAsync()).Changed);
	}

	[Fact]
	public async Task Membership_OnALaterPage_IsFound()
	{
		using EntraStepsHost host = new();
		AnswerMemberships(host, "users/x/memberOf?$skiptoken=1");

		Assert.False((await host.AddAsync()).Changed);
	}

	// Not to have seen all groups is not to know that the user is no member
	[Fact]
	public async Task Membership_WithPagesWithoutEnd_Fails()
	{
		using EntraStepsHost host = new();
		AnswerMemberships(host, "users/x/memberOf?$again=1");

		Assert.Contains("too many groups", (await FailedAsync(() => host.RemoveAsync())).Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task FindUsers_StopsFollowingPages()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = _ => new GraphAnswer(200, $$"""{"value":[],"@odata.nextLink":"{{host.Graph.Address}}users?$skiptoken=1"}""");

		EntraFindUsersResultV1 result = await host.FindAsync("a");

		Assert.True(result.Truncated);
		Assert.Equal(50, host.Graph.Requests.Count);
	}

	[Fact]
	public async Task ARefusedMembershipQuestion_Fails()
	{
		using EntraStepsHost host = new();
		host.Graph.Answer = static request => request.Method == "GET" && !request.Path.Contains("/memberOf", StringComparison.Ordinal)
			? new GraphAnswer(200, EntraStepsHost.User())
			: new GraphAnswer(403, DENIED);

		Assert.Contains("403", (await FailedAsync(() => host.AddAsync())).Message, StringComparison.Ordinal);
	}

	// The first page of memberships leads to the given one; a page asked for with a skip token holds the group
	private static void AnswerMemberships(EntraStepsHost host, string next) => host.Graph.Answer = request =>
	{
		if (request.Path.Contains("skiptoken", StringComparison.Ordinal))
		{
			return new GraphAnswer(200, $$"""{"value":[{"id":"{{EntraStepsHost.GROUP}}"}]}""");
		}

		if (request.Path.Contains("/memberOf", StringComparison.Ordinal))
		{
			return new GraphAnswer(200, $$"""{"value":[],"@odata.nextLink":"{{host.Graph.Address + next}}"}""");
		}

		return request.Method == "GET" ? new GraphAnswer(200, EntraStepsHost.User()) : new GraphAnswer(request.Method == "DELETE" ? 404 : 400, DENIED);
	};
}
