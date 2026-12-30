// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>Turns the messages of one queue into workflow starts and events.</summary>
/// <param name="name">The name of the subscription.</param>
/// <param name="options">The options of the consumers.</param>
internal sealed class SqsConsumer(string name, IOptionsMonitor<SqsConsumerOptions> options) : IHostedService
{
	/// <summary>Gets the name of the subscription.</summary>
	public string Name { get; } = name;

	/// <summary>Gets the options of the consumers.</summary>
	public IOptionsMonitor<SqsConsumerOptions> Options { get; } = options;

	/// <inheritdoc/>
	public Task StartAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
