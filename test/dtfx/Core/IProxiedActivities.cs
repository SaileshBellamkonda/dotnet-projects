// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LLL.DurableTask.Worker.Attributes;

namespace GoldBull.DTFx.Core;

/// <summary>
/// An activity contract the client proxy tests create proxies of. It is public because Castle DynamicProxy builds the proxy type in its own assembly.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Castle DynamicProxy builds the proxy type in its own assembly, which must see the interface.")]
public interface IProxiedActivities
{
	/// <summary>An activity with a result.</summary>
	/// <returns>The result.</returns>
	[Activity(Name = "Proxied/Read", Version = "V1")]
	Task<string> ReadAsync();

	/// <summary>An activity without a result.</summary>
	/// <returns>A task that completes when the activity has run.</returns>
	[Activity(Name = "Proxied/Write", Version = "V1")]
	Task WriteAsync();

	/// <summary>A generic activity.</summary>
	/// <typeparam name="TValue">The type of the value.</typeparam>
	/// <param name="value">The value.</param>
	/// <returns>The result.</returns>
	[Activity(Name = "Proxied/Echo", Version = "V1")]
	Task<string> EchoAsync<TValue>(TValue value);
}
