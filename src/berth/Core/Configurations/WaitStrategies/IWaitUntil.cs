// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;

	using JetBrains.Annotations;

	/// <summary>
	/// Defines a condition that is repeatedly evaluated until it becomes true.
	/// </summary>
	[PublicAPI]
	public interface IWaitUntil
	{
		/// <summary>
		/// Evaluates the condition asynchronously against the specified container.
		/// </summary>
		/// <param name="container">The container to check the condition for.</param>
		/// <returns>A task that returns <c>true</c> when the condition is satisfied; otherwise, <c>false</c>.</returns>
		Task<bool> UntilAsync(IContainer container);
	}
}
