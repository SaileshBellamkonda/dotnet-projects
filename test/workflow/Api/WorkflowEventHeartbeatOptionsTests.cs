// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the heartbeat interval of the events streams: its default, that it binds from configuration, and the bounds
/// <c>AddWorkflowApi</c> holds it to.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowEventHeartbeatOptionsTests
{
	[Fact]
	public void TheDefault_IsFifteenSeconds_WellUnderTheForwardersTimeout()
	{
		Assert.Equal(TimeSpan.FromSeconds(15), new WorkflowApiOptions().EventHeartbeatInterval);
		Assert.True(new WorkflowApiOptions().EventHeartbeatInterval < TimeSpan.FromSeconds(100) / 4);
	}

	[Fact]
	public void TheInterval_BindsFromTheConfigurationSection()
	{
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["WorkflowApi:EventHeartbeatInterval"] = "00:00:00.050" })
			.Build();

		WorkflowApiOptions options = configuration.GetSection(WorkflowApiOptions.SECTION_NAME).Get<WorkflowApiOptions>()!;

		Assert.Equal(TimeSpan.FromMilliseconds(50), options.EventHeartbeatInterval);
	}

	[Theory]
	[InlineData("00:00:00.050")]
	[InlineData("00:00:15")]
	[InlineData("00:01:00")]
	public void AnInterval_AboveZeroAndAtMostSixtySeconds_IsAccepted(string interval)
	{
		ArgumentNullException.ThrowIfNull(interval);

		Exception? failure = Record.Exception(() => AddWorkflowApi(TimeSpan.Parse(interval, CultureInfo.InvariantCulture)));

		Assert.Null(failure);
	}

	[Theory]
	[InlineData("00:00:00")]
	[InlineData("-00:00:01")]
	[InlineData("00:01:00.001")]
	[InlineData("00:01:01")]
	[InlineData("01:00:00")]
	public void AnInterval_OfZeroOrLess_OrOverSixtySeconds_IsRefusedAtStartup(string interval)
	{
		ArgumentNullException.ThrowIfNull(interval);

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
			() => AddWorkflowApi(TimeSpan.Parse(interval, CultureInfo.InvariantCulture)));

		Assert.Contains("WorkflowApi:EventHeartbeatInterval", failure.Message, StringComparison.Ordinal);
	}

	private static void AddWorkflowApi(TimeSpan interval)
	{
		_ = new ServiceCollection().AddWorkflowApi(
			new WorkflowApiOptions
			{
				EventHeartbeatInterval = interval,
				Authentication = new WorkflowApiAuthenticationOptions { DisableAuthorization = true },
			},
			new DevelopmentEnvironment());
	}

	/// <summary>The environment in which the authorization bypass is allowed, so that only the interval decides.</summary>
	private sealed class DevelopmentEnvironment : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = Environments.Development;

		public string ApplicationName { get; set; } = "Workflow.Api.Tests";

		public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}
}
