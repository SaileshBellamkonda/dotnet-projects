// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>Proves the ordering of middleware with the builder of a server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PipelineBuilderTests
{
	private const string OWNER = "contoso";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Verifies that blocks and their entries run in the order declared.</summary>
	[Fact, Trait("Case", "TC-MWREG-020")]
	public async Task UseMiddleware_WithBlocks_ShouldRunThemInTheOrderDeclared()
	{
		// Arrange
		await using Servers servers = new();
		_ = Named(servers, "a", "b", "c").UseMiddleware(static pipeline => pipeline
			.ForAll(static all => all.Use("contoso/c"))
			.For<SshCommandMiddlewareContext>(static commands => commands.Use("contoso/b").Use("contoso/a")));

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Command(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["c", "b", "a", "/a", "/b", "/c"], ran);
	}

	/// <summary>Verifies that what no block places runs last.</summary>
	[Fact, Trait("Case", "TC-MWREG-021")]
	public async Task UseMiddleware_PlacingOne_ShouldRunTheOthersAfterInTheOrderAdded()
	{
		// Arrange
		await using Servers servers = new();
		_ = Named(servers, "a", "b", "c").UseMiddleware(static pipeline => pipeline.ForAll(static all => all.Use("contoso/c")));

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Command(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["c", "a", "b", "/b", "/a", "/c"], ran);
	}

	/// <summary>Verifies that the blocks of a later call follow those of an earlier one.</summary>
	[Fact, Trait("Case", "TC-MWREG-022")]
	public async Task UseMiddleware_CalledTwice_ShouldAppendTheBlocks()
	{
		// Arrange
		await using Servers servers = new();
		_ = Named(servers, "a", "b")
			.UseMiddleware(static pipeline => pipeline.ForAll(static all => all.Use("contoso/b")))
			.UseMiddleware(static pipeline => pipeline.ForAll(static all => all.Use("contoso/a")));

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Command(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["b", "a", "/a", "/b"], ran);
	}

	/// <summary>Verifies that a block applies to its context type only, and that Use of a class registers it.</summary>
	[Fact, Trait("Case", "TC-MWREG-023")]
	public async Task UseMiddleware_WithABlockThatDoesNotMatch_ShouldNotCallTheClassThere()
	{
		// Arrange
		await using Servers servers = new();
		_ = servers.Add().UseMiddleware(static pipeline => pipeline
			.For<SshCommandMiddlewareContext>(static commands => commands.Use<GuardOfClass>()));

		// Act
		IReadOnlyList<string> shell = await servers.RunAsync(Contexts.Shell(), cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<string> command = await servers.RunAsync(Contexts.Command(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(shell);
		Assert.Equal(["class", "/class"], command);
	}

	/// <summary>Verifies that an unknown name stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-024")]
	public async Task StartAsync_WithAnUnknownName_ShouldGiveTheName()
	{
		// Arrange
		await using ServerHost host = new(static server => server
			.UseMiddleware(static pipeline => pipeline.ForAll(static all => all.Use("contoso/nobody"))));

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		// Assert
		Assert.Contains("contoso/nobody", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a name in a block of a context it does not handle stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-025")]
	public async Task StartAsync_WithANameInTheWrongBlock_ShouldGiveTheName()
	{
		// Arrange
		await using ServerHost host = new(static server => server
			.AddMiddleware(OWNER, "guard", new Recording<SshCommandMiddlewareContext>("guard", new Journal()))
			.UseMiddleware(static pipeline => pipeline.For<SshShellMiddlewareContext>(static shells => shells.Use("contoso/guard"))));

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		// Assert
		Assert.Contains("contoso/guard", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a class handling a context and its base stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-026")]
	public async Task StartAsync_WithAClassOfAContextAndItsBase_ShouldNameTheClass()
	{
		// Arrange
		await using ServerHost host = new(static server => server.AddMiddleware(OWNER, "twice", new CommandAndRequest()));

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		// Assert
		Assert.Contains(nameof(CommandAndRequest), failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a middleware placed twice in overlapping blocks stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-027")]
	public async Task StartAsync_WithAMiddlewarePlacedTwiceInOverlappingBlocks_ShouldNameIt()
	{
		// Arrange
		await using ServerHost host = new(static server => server
			.AddMiddleware(OWNER, "audit", new Recording<SshServerContext>("audit", new Journal()))
			.UseMiddleware(static pipeline => pipeline
				.ForAll(static all => all.Use("contoso/audit"))
				.For<SshCommandMiddlewareContext>(static commands => commands.Use("contoso/audit"))));

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		// Assert
		Assert.Contains("contoso/audit", failure.Message, StringComparison.Ordinal);
		Assert.Contains("twice", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a class cannot run twice by being placed by class and registered by name.</summary>
	[Fact, Trait("Case", "TC-MWREG-027")]
	public async Task StartAsync_WithAClassPlacedByClassAndRegisteredByName_ShouldFail()
	{
		// Arrange
		await using ServerHost host = new(static server =>
		{
			server.Services.AddSingleton<Journal>();
			_ = server
				.AddMiddleware(OWNER, "guard", new GuardOfClass(new Journal()))
				.UseMiddleware(static pipeline => pipeline.For<SshCommandMiddlewareContext>(static commands => commands.Use<GuardOfClass>()));
		});

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		// Assert
		Assert.Contains("placed by its class", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that one class can be placed in two blocks that do not overlap.</summary>
	[Fact, Trait("Case", "TC-MWREG-028")]
	public async Task UseMiddleware_PlacingInBlocksThatDoNotOverlap_ShouldStartAndRunOnceInEach()
	{
		// Arrange
		await using ServerHost host = new(static server =>
		{
			server.Services.AddSingleton<Journal>();
			_ = server.UseMiddleware(Both);
		});
		await host.StartServicesAsync(Token);
		await using Servers servers = new();
		_ = servers.Add().UseMiddleware(Both);

		// Act
		IReadOnlyList<string> command = await servers.RunAsync(Contexts.Command(), cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<string> shell = await servers.RunAsync(Contexts.Shell(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["both"], command);
		Assert.Equal(["both"], shell);
	}

	/// <summary>Verifies that a middleware of the marker only stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-030")]
	public async Task StartAsync_WithAMiddlewareNoPipelineRuns_ShouldNameIt()
	{
		// Arrange
		await using ServerHost host = new(static server => server.AddMiddleware(OWNER, "idle", new MarkerOnly()));

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		// Assert
		Assert.Contains("contoso/idle", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an added context type is checked at start, and that its middleware needs it.</summary>
	[Fact, Trait("Case", "TC-MWREG-031")]
	public async Task StartAsync_WithAnAddedContextType_ShouldCheckItsMiddleware()
	{
		// Arrange
		await using ServerHost unknown = new(static server => server
			.AddMiddleware(OWNER, "own", new Recording<CustomContext>("own", new Journal())));
		await using ServerHost added = new(static server => server
			.AddMiddlewareContext<CustomContext>()
			.AddMiddleware(OWNER, "own", new Recording<CustomContext>("own", new Journal())));
		await using ServerHost twice = new(static server => server
			.AddMiddlewareContext<CustomContext>()
			.AddMiddleware(OWNER, "twice", new CustomAndBase()));

		// Act
		OptionsValidationException never = await Assert.ThrowsAsync<OptionsValidationException>(() => unknown.StartServicesAsync(Token));
		await added.StartServicesAsync(Token);
		OptionsValidationException both = await Assert.ThrowsAsync<OptionsValidationException>(() => twice.StartServicesAsync(Token));

		// Assert
		Assert.Contains("contoso/own", never.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(CustomAndBase), both.Message, StringComparison.Ordinal);
	}

	private static void Both(ISshServerPipelineBuilder pipeline) => pipeline
		.For<SshCommandMiddlewareContext>(static commands => commands.Use<CommandAndShell>())
		.For<SshShellMiddlewareContext>(static shells => shells.Use<CommandAndShell>());

	private static ISshServerBuilder Named(Servers servers, params string[] names)
	{
		ISshServerBuilder builder = servers.Add();

		foreach (string name in names)
		{
			_ = builder.AddMiddleware(OWNER, name, servers.Middleware<SshServerContext>(name));
		}

		return builder;
	}
}
