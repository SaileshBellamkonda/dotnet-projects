// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Verifies what <see cref="WorkflowServerFactory"/> leaves behind in the process.
/// </summary>
[Collection(nameof(WorkflowServerCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowServerFactoryTests
{
	/// <summary>
	/// Verifies that disposing the factory gives each variable it set the value it had before, which is none when it had none.
	/// </summary>
	[Fact]
	public void Dispose_GivesTheVariablesTheirPreviousValues()
	{
		// Arrange
		string? environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
		string? renderMode = Environment.GetEnvironmentVariable("Ui__RenderMode");
		Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "SetBefore");
		Environment.SetEnvironmentVariable("Ui__RenderMode", null);
		try
		{
			// Act
			using (new WorkflowServerFactory())
			{
				Assert.Equal("Development", Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"));
			}

			// Assert
			Assert.Equal("SetBefore", Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"));
			Assert.Null(Environment.GetEnvironmentVariable("Ui__RenderMode"));
		}
		finally
		{
			Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", environment);
			Environment.SetEnvironmentVariable("Ui__RenderMode", renderMode);
		}
	}
}
