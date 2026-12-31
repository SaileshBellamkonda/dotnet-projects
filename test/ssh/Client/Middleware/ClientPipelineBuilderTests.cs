// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>Proves the ordering of middleware with the builder of a client.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClientPipelineBuilderTests
{
	private const string OWNER = "contoso";

	/// <summary>Verifies that blocks and their entries run in the order declared.</summary>
	[Fact, Trait("Case", "TC-MWREG-020")]
	public async Task UseMiddleware_WithBlocks_ShouldRunThemInTheOrderDeclared()
	{
		// Arrange
		Journal journal = new();
		ServiceCollection services = new();
		_ = Named(services, journal, "a", "b", "c").UseMiddleware(static pipeline => pipeline
			.ForAll(static all => all.Use("contoso/c"))
			.For<SshClientCommandMiddlewareContext>(static commands => commands.Use("contoso/b").Use("contoso/a")));

		// Act
		IReadOnlyList<string> ran = await ClientRun.RunAsync(services, journal, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["c", "b", "a"], ran);
	}

	/// <summary>Verifies that what no block places runs last.</summary>
	[Fact, Trait("Case", "TC-MWREG-021")]
	public async Task UseMiddleware_PlacingOne_ShouldRunTheOthersAfterInTheOrderAdded()
	{
		// Arrange
		Journal journal = new();
		ServiceCollection services = new();
		_ = Named(services, journal, "a", "b", "c").UseMiddleware(static pipeline => pipeline
			.For<SshOperationMiddlewareContext>(static operations => operations.Use("contoso/c")));

		// Act
		IReadOnlyList<string> ran = await ClientRun.RunAsync(services, journal, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["c", "a", "b"], ran);
	}

	/// <summary>Verifies that Use of a class registers and places it.</summary>
	[Fact, Trait("Case", "TC-MWREG-023")]
	public async Task UseMiddleware_WithAClass_ShouldRegisterAndRunIt()
	{
		// Arrange
		Journal journal = new();
		ServiceCollection services = new();
		services.AddSingleton(journal);
		_ = services.AddSshClient().UseMiddleware(static pipeline => pipeline
			.For<SshClientCommandMiddlewareContext>(static commands => commands.Use<GuardOfClass>()));

		// Act
		IReadOnlyList<string> ran = await ClientRun.RunAsync(services, journal, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["class"], ran);
	}

	/// <summary>Verifies that an unknown name stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-024")]
	public async Task StartAsync_WithAnUnknownName_ShouldGiveTheName()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSshClient().UseMiddleware(static pipeline => pipeline.ForAll(static all => all.Use("contoso/nobody")));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Contains("contoso/nobody", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a middleware of the marker only stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-030")]
	public async Task StartAsync_WithAMiddlewareNoPipelineRuns_ShouldNameIt()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSshClient().AddMiddleware(OWNER, "idle", new MarkerOnly());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Contains("contoso/idle", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an added context type is known at start.</summary>
	[Fact, Trait("Case", "TC-MWREG-031")]
	public async Task StartAsync_WithAnAddedContextType_ShouldStart()
	{
		// Arrange
		Journal journal = new();
		ServiceCollection services = new();
		_ = services.AddSshClient()
			.AddMiddlewareContext<OwnContext>()
			.AddMiddleware(OWNER, "own", new Recording<OwnContext>("own", journal));

		// Act
		IReadOnlyList<string> ran = await ClientRun.RunAsync(services, journal, TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(ran);
	}

	private static ISshClientBuilder Named(IServiceCollection services, Journal journal, params string[] names)
	{
		ISshClientBuilder builder = services.AddSshClient();

		foreach (string name in names)
		{
			_ = builder.AddMiddleware(OWNER, name, new Recording<SshClientContext>(name, journal));
		}

		return builder;
	}
}
