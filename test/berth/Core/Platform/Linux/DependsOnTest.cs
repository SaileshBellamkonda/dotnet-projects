// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

using System.Diagnostics.CodeAnalysis;

[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
public sealed class DependsOnTest : IAsyncLifetime
{
	private readonly FilterByProperty _filters = new FilterByProperty();

	private readonly IList<IAsyncDisposable> _disposables = new List<IAsyncDisposable>();

	private readonly string _labelKey = Guid.NewGuid().ToString("D");

	private readonly string _labelValue = Guid.NewGuid().ToString("D");

	public DependsOnTest()
	{
		_filters.Add("label", string.Join("=", _labelKey, _labelValue));
	}

	public async ValueTask InitializeAsync()
	{
		var childContainer1 = new ContainerBuilder(CommonImages.Alpine)
			.WithLabel(_labelKey, _labelValue)
			.Build();

		var childContainer2 = new ContainerBuilder(CommonImages.Alpine)
			.WithLabel(_labelKey, _labelValue)
			.Build();

		var network = new NetworkBuilder()
			.WithLabel(_labelKey, _labelValue)
			.Build();

		var volume = new VolumeBuilder()
			.WithLabel(_labelKey, _labelValue)
			.Build();

		var parentContainer = new ContainerBuilder(CommonImages.Alpine)
			.DependsOn(childContainer1)
			.DependsOn(childContainer2)
			.DependsOn(network)
			.DependsOn(volume, "/workdir")
			.WithLabel(_labelKey, _labelValue)
			.Build();

		await parentContainer.StartAsync()
			.ConfigureAwait(false);

		_disposables.Add(parentContainer);
		_disposables.Add(childContainer1);
		_disposables.Add(childContainer2);
		_disposables.Add(network);
		_disposables.Add(volume);
	}

	public async ValueTask DisposeAsync()
	{
		await Task.WhenAll(_disposables.Select(disposable => disposable.DisposeAsync().AsTask()))
			.ConfigureAwait(false);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task DependsOnCreatesDependentResources()
	{
		// Given
		var runtime = RuntimeProvider.Get(null);

		// When
		var containers = await runtime.Containers.ListAsync(_filters, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		var networks = await runtime.Networks.ListAsync(_filters, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		var response = await runtime.Volumes.ListAsync(_filters, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(3, containers.Count);
		Assert.Single(networks);
		Assert.Single(response);
	}
}
