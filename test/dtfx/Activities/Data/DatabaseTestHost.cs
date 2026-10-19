// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data.Common;

using GoldBull.DTFx.Activities.Data.Internal;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// The activities under test over a capturing provider that is registered under a unique name and unregistered again on disposal.
/// </summary>
internal sealed class DatabaseTestHost : IDisposable
{
	private readonly string _providerName = "fake-" + Guid.NewGuid().ToString("N");

	/// <summary>
	/// Initializes a new instance of the <see cref="DatabaseTestHost"/> class.
	/// </summary>
	/// <param name="configure">An optional action that adjusts the options before the activities are created.</param>
	/// <param name="meterFactory">An optional meter factory handed to the activities; when <see langword="null"/> they use the shared product meter.</param>
	public DatabaseTestHost(Action<DatabaseOptions>? configure = null, IMeterFactory? meterFactory = null)
	{
		DbProviderFactories.RegisterFactory(_providerName, Factory);
		DatabaseOptions options = new() { ConnectionString = "Fake", ProviderName = _providerName };
		configure?.Invoke(options);
		Activities = new DatabaseActivities(options, NullLogger<DatabaseActivities>.Instance, meterFactory);
	}

	/// <summary>
	/// Gets the invariant name the capturing provider is registered under.
	/// </summary>
	/// <value>The unique provider name.</value>
	public string ProviderName => _providerName;

	/// <summary>
	/// Gets the provider factory that records the commands.
	/// </summary>
	/// <value>The capturing factory.</value>
	public CapturingDbProviderFactory Factory { get; } = new();

	/// <summary>
	/// Gets the activities under test.
	/// </summary>
	/// <value>The database activities.</value>
	public DatabaseActivities Activities { get; }

	/// <summary>
	/// Gets the only command the activities executed.
	/// </summary>
	/// <value>The captured command.</value>
	public CapturingDbCommand Command => Assert.Single(Factory.Commands);

	/// <inheritdoc/>
	public void Dispose() => DbProviderFactories.UnregisterFactory(_providerName);
}
