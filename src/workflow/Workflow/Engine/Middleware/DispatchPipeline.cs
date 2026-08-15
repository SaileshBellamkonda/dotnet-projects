// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Middleware;

/// <summary>
/// Composes an ordered set of middleware components into a single delegate chain, each wrapping the next.
/// </summary>
/// <remarks>
/// <see cref="Use"/>'s naming deliberately echoes ASP.NET Core's <c>IApplicationBuilder.Use</c> — the same
/// wrap-the-next-delegate composition, and a vocabulary already familiar to any .NET reader.
/// </remarks>
internal sealed class DispatchPipeline
{
	private readonly List<Func<DispatchStage, DispatchStage>> _components = [];

	/// <summary>Adds a middleware component to the end of the pipeline.</summary>
	/// <param name="middleware">The middleware to add; its second parameter continues the pipeline.</param>
	public void Use(Func<DispatchContext, Func<Task>, Task> middleware)
		=> _components.Add(next => context => middleware(context, () => next(context)));

	/// <summary>Runs the pipeline, ending with <paramref name="terminal"/> once every middleware component has called through to it.</summary>
	/// <param name="context">The shared context for this run.</param>
	/// <param name="terminal">The delegate invoked once every middleware component has run.</param>
	/// <returns>A task that completes once the whole pipeline finishes.</returns>
	public Task RunAsync(DispatchContext context, DispatchStage terminal)
	{
		DispatchStage handler = terminal;
		for (int i = _components.Count - 1; i >= 0; i--)
		{
			handler = _components[i](handler);
		}

		return handler(context);
	}
}
