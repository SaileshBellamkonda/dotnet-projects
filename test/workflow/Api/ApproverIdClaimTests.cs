// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Workflow.Api.Security;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves who the default approver resolver takes a caller for when the claims that name a person are configured, and
/// which settings stop the host at start. The claim names are Microsoft Entra ID's: <c>tid</c> and <c>oid</c> name a
/// person the same way for every application, <c>scp</c> is in user tokens only, and <c>idtyp</c> of <c>app</c> marks an
/// application's own token.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApproverIdClaimTests
{
	private const string TENANT = "9188040d-6c67-4c5b-b112-36a304b66dad";
	private const string OBJECT = "00000000-0000-0000-66f3-3332eca7ea81";

	[Theory]
	[InlineData("tid,oid", TENANT + "/" + OBJECT)]
	[InlineData("oid,tid", OBJECT + "/" + TENANT)]
	[InlineData("TID,OID", TENANT + "/" + OBJECT)]
	[InlineData("email", "alice@contoso.example")]
	public void TheListedClaims_AreJoinedInTheirOrder(string claimTypes, string expected)
		=> Assert.Equal(expected, Resolve(claimTypes, null, ("sub", "alice"), ("tid", TENANT), ("oid", OBJECT), ("email", "alice@contoso.example")));

	[Fact]
	public void TheSubjectIsNotNeeded_AsAChatMapperCannotKnowIt()
		=> Assert.Equal(TENANT + "/" + OBJECT, Resolve("tid,oid", null, ("tid", TENANT), ("oid", OBJECT)));

	[Theory]
	[InlineData("missing")]
	[InlineData("blank")]
	[InlineData("twice")]
	[InlineData("holds the separator")]
	public void AListedClaimThatIsNotThereExactlyOnceAndWellFormed_GivesNoId_AlsoWithASubject(string what)
	{
		List<(string, string)> claims = [("sub", "alice"), ("tid", TENANT)];
		switch (what)
		{
			case "blank":
				claims.Add(("oid", " "));
				break;
			case "twice":
				claims.Add(("oid", OBJECT));
				claims.Add(("oid", OBJECT));
				break;
			case "holds the separator":
				claims.Add(("oid", "a/b"));
				break;
		}

		Assert.Null(Resolve("tid,oid", null, [.. claims]));
	}

	[Theory]
	[InlineData("idtyp", "app")]
	[InlineData("azp", "alice")]
	[InlineData("appid", OBJECT)]
	[InlineData("client_id", TENANT)]
	[InlineData("cid", OBJECT)]
	public void AnApplicationStaysRefused_WithListedClaims(string type, string value)
		=> Assert.Null(Resolve("tid,oid", null, ("sub", "alice"), ("tid", TENANT), ("oid", OBJECT), (type, value)));

	// A person's object id can be the subject of their token, so that says nothing about an application.
	[Fact]
	public void AnObjectIdThatIsTheSubject_IsNoApplication()
		=> Assert.Equal(TENANT + "/" + OBJECT, Resolve("tid,oid", null, ("sub", OBJECT), ("tid", TENANT), ("oid", OBJECT), ("azp", "a-client")));

	[Theory]
	[InlineData(null, "alice")]
	[InlineData("tid,oid", TENANT + "/" + OBJECT)]
	public void AUserTokenWithItsRequiredClaims_HasAnId(string? claimTypes, string expected)
		=> Assert.Equal(expected, Resolve(claimTypes, "scp,name", ("sub", "alice"), ("tid", TENANT), ("oid", OBJECT), ("scp", "workflow.approvals.decide"), ("name", "Alice")));

	// An application's token without idtyp whose client id is not its subject passes every other check.
	[Theory]
	[InlineData(null)]
	[InlineData("tid,oid")]
	public void ACallerWithoutARequiredClaim_HasNoId(string? claimTypes)
	{
		(string, string)[] application = [("sub", "service-principal"), ("tid", TENANT), ("oid", OBJECT), ("azp", "a-client")];

		Assert.NotNull(Resolve(claimTypes, null, application));
		Assert.Null(Resolve(claimTypes, "scp", application));
		Assert.Null(Resolve(claimTypes, "scp", [.. application, ("scp", "")]));
		Assert.Null(Resolve(claimTypes, "scp", [.. application, ("scp", "a"), ("scp", " ")]));
	}

	[Theory]
	[InlineData("ApproverIdClaimTypes", "tid, ")]
	[InlineData("ApproverIdClaimTypes", "tid,TID")]
	[InlineData("ApproverIdClaimTypes", "oid")]
	[InlineData("ApproverIdClaimTypes", "sub,OID")]
	[InlineData("RequiredUserClaimTypes", "")]
	[InlineData("RequiredUserClaimTypes", "scp,scp")]
	public void SettingsThatCannotWork_StopTheHostAtStart_AlsoWithAuthorizationDisabled(string setting, string claimTypes)
	{
		ArgumentNullException.ThrowIfNull(claimTypes);

		foreach (bool disabled in (bool[])[false, true])
		{
			WorkflowApiOptions options = new()
			{
				Authentication = new() { Authority = "https://issuer.test", Audience = "api", DisableAuthorization = disabled },
			};
			IReadOnlyList<string> listed = claimTypes.Split(',');
			if (setting == "ApproverIdClaimTypes")
			{
				options.Authentication.ApproverIdClaimTypes = listed;
			}
			else
			{
				options.Authentication.RequiredUserClaimTypes = listed;
			}

			InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
				() => new ServiceCollection().AddWorkflowApiSecurity(options, new DevelopmentEnvironment()));
			Assert.Contains(setting, failure.Message, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void TheSettings_AreReadFromConfiguration()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Authentication:ApproverIdClaimTypes:0"] = "tid",
			["Authentication:ApproverIdClaimTypes:1"] = "oid",
			["Authentication:RequiredUserClaimTypes:0"] = "scp",
		}).Build();

		WorkflowApiOptions options = configuration.Get<WorkflowApiOptions>()!;

		Assert.Equal(["tid", "oid"], options.Authentication.ApproverIdClaimTypes);
		Assert.Equal(["scp"], options.Authentication.RequiredUserClaimTypes);
	}

	private static string? Resolve(string? claimTypes, string? required, params (string Type, string Value)[] claims)
	{
		WorkflowApiAuthenticationOptions options = new()
		{
			ApproverIdClaimTypes = claimTypes?.Split(',') ?? [],
			RequiredUserClaimTypes = required?.Split(',') ?? [],
		};
		ClaimsIdentity identity = new(claims.Select(static claim => new Claim(claim.Type, claim.Value)), "test");

		return new SubjectWorkflowApprovalUserResolver(options).GetUserId(new ClaimsPrincipal(identity));
	}

	private sealed class DevelopmentEnvironment : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = "Development";

		public string ApplicationName { get; set; } = "tests";

		public string ContentRootPath { get; set; } = string.Empty;

		public IFileProvider ContentRootFileProvider { get; set; } = null!;
	}
}
