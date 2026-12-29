// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.OpsRotaPlus.Workflow;

using Microsoft.Extensions.Options;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>Readiness of a running host: both schemas and the fallback group.</summary>
[Collection(DatabaseCollection.Name)]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
public sealed class ReadinessStartupTests(DatabaseFixture database)
{
	[Fact]
	public async Task AFallbackGroupThatDoesNotExist_IsNotReady()
	{
		// A delivery that cannot be applied would page nobody, while the sender is told that it was taken.
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using ServerFactory factory = new(ServerFactory.ValidSettings(await database.CreateDatabaseAsync()));
		using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

		using HttpResponseMessage answer = await client.GetAsync(new Uri("/health", UriKind.Relative), cancellationToken);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
	}

	[Theory]
	[InlineData(true, HttpStatusCode.OK)]
	[InlineData(false, HttpStatusCode.ServiceUnavailable)]
	public async Task WithAFallbackGroup_ReadinessFollowsTheGroupOfFailedDeliveries(bool assignmentGroupExists, HttpStatusCode expected)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Dictionary<string, string?> settings = ServerFactory.ValidSettings(await database.CreateDatabaseAsync());
		using ServerFactory factory = new(settings);
		using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
		IOpsRotaPlusDataOperations data = factory.Services.GetRequiredService<IOpsRotaPlusDataOperations>();
		factory.Services.GetRequiredService<IOptions<OpsRotaPlusStepsOptions>>().Value.FallbackGroupId =
			await data.CreateGroupAsync(new GroupCreateRequest { Name = "Fallback" }, cancellationToken);
		if (assignmentGroupExists)
		{
			factory.Services.GetRequiredService<IOptions<OpsRotaPlusIntakeOptions>>().Value.FailureAssignmentGroupId =
				await data.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = "ops", GroupName = "Operations" }, cancellationToken);
		}

		using HttpResponseMessage answer = await client.GetAsync(new Uri("/health", UriKind.Relative), cancellationToken);

		Assert.Equal(expected, answer.StatusCode);
	}
}
