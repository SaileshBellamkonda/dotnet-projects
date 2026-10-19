// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Middleware;

/// <summary>Proves <see cref="DispatchPipeline"/> composes middleware in registration order around a terminal delegate.</summary>
public sealed class DispatchPipelineTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunAsync_NoMiddleware_InvokesTerminalDirectly()
	{
		DispatchPipeline pipeline = new();
		bool terminalRan = false;

		await pipeline.RunAsync(new DispatchContext(), _ =>
		{
			terminalRan = true;
			return Task.CompletedTask;
		});

		Assert.True(terminalRan);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunAsync_MiddlewareRunsInRegistrationOrder_WrappingTheTerminal()
	{
		DispatchPipeline pipeline = new();
		List<string> order = [];

		pipeline.Use(async (context, next) =>
		{
			order.Add("before-1");
			await next().ConfigureAwait(false);
			order.Add("after-1");
		});
		pipeline.Use(async (context, next) =>
		{
			order.Add("before-2");
			await next().ConfigureAwait(false);
			order.Add("after-2");
		});

		await pipeline.RunAsync(new DispatchContext(), _ =>
		{
			order.Add("terminal");
			return Task.CompletedTask;
		});

		Assert.Equal(["before-1", "before-2", "terminal", "after-2", "after-1"], order);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunAsync_MiddlewareDoesNotCallNext_ShortCircuitsTheRemainingPipeline()
	{
		DispatchPipeline pipeline = new();
		bool secondMiddlewareRan = false;
		bool terminalRan = false;

		pipeline.Use((context, next) => Task.CompletedTask); // Deliberately never calls `next()`.
		pipeline.Use((context, next) =>
		{
			secondMiddlewareRan = true;
			return next();
		});

		await pipeline.RunAsync(new DispatchContext(), _ =>
		{
			terminalRan = true;
			return Task.CompletedTask;
		});

		Assert.False(secondMiddlewareRan);
		Assert.False(terminalRan);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunAsync_SharesTheSameContextAcrossAllMiddlewareAndTheTerminal()
	{
		DispatchPipeline pipeline = new();
		DispatchContext context = new();
		context.SetProperty("marker", "seed");

		DispatchContext? seenByMiddleware = null;
		DispatchContext? seenByTerminal = null;

		pipeline.Use(async (ctx, next) =>
		{
			seenByMiddleware = ctx;
			await next().ConfigureAwait(false);
		});

		await pipeline.RunAsync(context, ctx =>
		{
			seenByTerminal = ctx;
			return Task.CompletedTask;
		});

		Assert.Same(context, seenByMiddleware);
		Assert.Same(context, seenByTerminal);
		Assert.Equal("seed", seenByTerminal!.GetProperty<string>("marker"));
	}
}
