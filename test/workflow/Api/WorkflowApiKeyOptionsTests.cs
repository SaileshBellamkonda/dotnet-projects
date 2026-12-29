// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Workflow.Api.Configuration;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests how the static API keys of the configuration bind and what start-up accepts of them.
/// </summary>
/// <remarks>
/// The binding tests go through the same call a host uses, <c>GetSection("WorkflowApi").Get&lt;WorkflowApiOptions&gt;()</c>,
/// and pin what the configuration binder really does with <c>WorkflowNames</c>, so that a change of the binder shows up here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowApiKeyOptionsTests
{
	[Fact]
	public void WorkflowNames_Absent_BindsToNull()
		=> Assert.Null(Bind("""{"Key":"k","Scopes":"s"}""").WorkflowNames);

	// A key that must see nothing cannot be written in configuration: an empty list is the same as no list.
	[Fact]
	public void WorkflowNames_EmptyList_BindsToNull()
		=> Assert.Null(Bind("""{"Key":"k","Scopes":"s","WorkflowNames":[]}""").WorkflowNames);

	[Fact]
	public void WorkflowNames_List_BindsEveryEntryInOrder()
		=> Assert.Equal(["Orders/*", "Billing"], Bind("""{"Key":"k","Scopes":"s","WorkflowNames":["Orders/*","Billing"]}""").WorkflowNames);

	[Fact]
	public void WorkflowNames_ListOfOne_IsNotTheStarPatternAddedToIt()
		=> Assert.Equal(["Orders"], Bind("""{"Key":"k","Scopes":"s","WorkflowNames":["Orders"]}""").WorkflowNames);

	// A scalar is not a list, so the binder does not read it: the key stays unrestricted.
	[Fact]
	public void WorkflowNames_ScalarString_BindsToNull()
		=> Assert.Null(Bind("""{"Key":"k","Scopes":"s","WorkflowNames":"Orders/*"}""").WorkflowNames);

	// The binder ignores a name it does not know, so a typo leaves the key unrestricted.
	[Fact]
	public void WorkflowNames_MisspelledProperty_BindsToNull()
		=> Assert.Null(Bind("""{"Key":"k","Scopes":"s","WorkflowName":["Orders"]}""").WorkflowNames);

	[Fact]
	public void Security_TwoKeysWithTheSameValue_StopTheHostWithoutNamingTheKey()
	{
		WorkflowApiOptions options = Options(
			new WorkflowApiKeyOptions { Key = "unrestricted-secret", Scopes = "workflow.workflows.read" },
			new WorkflowApiKeyOptions { Key = "other-secret", Scopes = "workflow.workflows.read" },
			new WorkflowApiKeyOptions { Key = "unrestricted-secret", Scopes = "workflow.workflows.read", WorkflowNames = ["Orders"] });

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
			() => new ServiceCollection().AddWorkflowApiSecurity(options, new TestEnvironment()));

		Assert.Contains("ApiKeys:2:Key", failure.Message, StringComparison.Ordinal);
		Assert.Contains("entry 0", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("unrestricted-secret", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Security_KeysThatDifferOnlyInCase_AreDifferentKeys()
	{
		WorkflowApiOptions options = Options(
			new WorkflowApiKeyOptions { Key = "Secret", Scopes = "workflow.workflows.read" },
			new WorkflowApiKeyOptions { Key = "secret", Scopes = "workflow.workflows.read" });

		Assert.Null(Record.Exception(() => new ServiceCollection().AddWorkflowApiSecurity(options, new TestEnvironment())));
	}

	[Theory]
	[InlineData("HubNames")]
	[InlineData("WorkflowNames")]
	public void Security_ABlankName_StopsTheHostAndNamesTheList(string list)
	{
		WorkflowApiKeyOptions key = new() { Key = "secret", Scopes = "workflow.workflows.read" };
		if (list == "HubNames")
		{
			key.HubNames = ["orders", " "];
		}
		else
		{
			key.WorkflowNames = ["Orders", ""];
		}

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
			() => new ServiceCollection().AddWorkflowApiSecurity(Options(key), new TestEnvironment()));

		Assert.Contains($"ApiKeys:0:{list} holds a blank name", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Security_NamedHubsAndWorkflows_AreAccepted()
	{
		WorkflowApiOptions options = Options(
			new WorkflowApiKeyOptions { Key = "secret", Scopes = "workflow.workflows.read", HubNames = ["orders"], WorkflowNames = ["Orders/*"] });

		Assert.Null(Record.Exception(() => new ServiceCollection().AddWorkflowApiSecurity(options, new TestEnvironment())));
	}

	[Fact]
	public void Security_TheThrottleOfKeys_ReadsTheClockOfTheHost()
	{
		ManualTimeProvider clock = new();
		using ServiceProvider services = Throttled(clock);
		ApiKeyFailureThrottle throttle = services.GetRequiredService<ApiKeyFailureThrottle>();

		throttle.RecordFailure(IPAddress.Loopback, "wrong");
		Assert.False(throttle.TryAcquire(IPAddress.Loopback, "wrong").Allowed);

		// Only the clock of the host has moved, so the window is over only for a throttle that reads it
		clock.Advance(TimeSpan.FromHours(1));

		Assert.True(throttle.TryAcquire(IPAddress.Loopback, "wrong").Allowed);
	}

	[Fact]
	public void Security_TheThrottleOfKeys_WorksForAHostWithoutAClock()
	{
		using ServiceProvider services = Throttled(clock: null);
		ApiKeyFailureThrottle throttle = services.GetRequiredService<ApiKeyFailureThrottle>();

		throttle.RecordFailure(IPAddress.Loopback, "wrong");

		Assert.False(throttle.TryAcquire(IPAddress.Loopback, "wrong").Allowed);
	}

	private static ServiceProvider Throttled(TimeProvider? clock)
	{
		WorkflowApiOptions options = Options();
		options.Authentication.ApiKeyFailureThrottle.MaxFailuresPerAddress = 1;
		ServiceCollection services = new();
		if (clock is not null)
		{
			services.AddSingleton(clock);
		}

		services.AddWorkflowApiSecurity(options, new TestEnvironment());
		return services.BuildServiceProvider();
	}

	private static WorkflowApiKeyOptions Bind(string keyJson)
	{
		string json = string.Concat("""{"WorkflowApi":{"Authentication":{"ApiKeys":[""", keyJson, "]}}}");
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));
		IConfiguration configuration = new ConfigurationBuilder().AddJsonStream(stream).Build();

		WorkflowApiOptions options = configuration.GetSection(WorkflowApiOptions.SECTION_NAME).Get<WorkflowApiOptions>()!;

		return Assert.Single(options.Authentication.ApiKeys);
	}

	private static WorkflowApiOptions Options(params WorkflowApiKeyOptions[] keys)
	{
		WorkflowApiOptions options = new();
		options.Authentication.Authority = "https://issuer.test";
		options.Authentication.Audience = "workflow-api-tests";
		options.Authentication.ApiKeys = keys;
		return options;
	}

	private sealed class TestEnvironment : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = Environments.Production;

		public string ApplicationName { get; set; } = "tests";

		public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}
}
