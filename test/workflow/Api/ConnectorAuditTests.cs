// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Workflow.Api.Diagnostics;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Api;

/// <summary>Who the audit log of the connectors names, and what it says of a refusal no handler explained.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorAuditTests
{
	// A token of an application has no subject of a user, so the client it was issued to is named
	[Theory]
	[InlineData("azp", "client:value")]
	[InlineData("appid", "client:value")]
	[InlineData("client_id", "client:value")]
	[InlineData("sub", "value")]
	[InlineData("name", "unknown")]
	public void Actor_WithoutAUserResolver_IsTakenFromTheClaims(string claim, string expected)
	{
		using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
		DefaultHttpContext context = new()
		{
			RequestServices = services,
			User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(claim, "value")], "test")),
		};

		Assert.Equal(expected, ConnectorAudit.Actor(context));
	}

	[Theory]
	[InlineData(StatusCodes.Status404NotFound, false, "404", "The request was not accepted.")]
	[InlineData(StatusCodes.Status200OK, true, "500", "The request failed.")]
	public void Write_ARefusalWithoutAReason_SaysWhatTheStatusTells(int status, bool failed, string logged, string reason)
	{
		using ConnectorLogs logs = new();
		using ServiceProvider services = new ServiceCollection().AddLogging(logging => logging.AddProvider(logs)).BuildServiceProvider();
		DefaultHttpContext context = new() { RequestServices = services };
		context.SetEndpoint(new Endpoint(requestDelegate: null, new EndpointMetadataCollection(new ConnectorAuditMetadata("retire")), displayName: null));
		context.Response.StatusCode = status;

		ConnectorAudit.Write(context, failed);

		ConnectorLog entry = Assert.Single(logs.Entries);
		Assert.Equal(logged, entry["Status"]);
		Assert.Equal(reason, entry["Reason"]);
		Assert.Equal("anonymous", entry["Actor"]);
	}
}
