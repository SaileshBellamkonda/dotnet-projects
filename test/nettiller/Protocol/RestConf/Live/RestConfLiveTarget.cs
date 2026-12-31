// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Docker.DotNet;
using DockerImageNotFoundException = Docker.DotNet.DockerImageNotFoundException;

namespace GoldBull.NetTiller.Protocol.RestConf.Live;

/// <summary>What the smoke rows read and write on a target.</summary>
/// <param name="ModuleName">A module that the YANG library of the target names.</param>
/// <param name="ReadPath">A small configuration subtree.</param>
/// <param name="ReadContains">A text that the subtree holds.</param>
/// <param name="WritePath">A harmless data node that the target does not hold when the lab starts.</param>
/// <param name="WriteBody">The JSON body that creates it.</param>
/// <param name="WrittenContains">A text that a read of the node holds once it is there.</param>
/// <param name="PatchPath">The resource a YANG Patch is sent to.</param>
/// <param name="PatchTarget">The target of its one edit, below <paramref name="PatchPath"/>.</param>
internal sealed record RestConfLiveModel(
	string ModuleName,
	string ReadPath,
	string ReadContains,
	string WritePath,
	string WriteBody,
	string WrittenContains,
	string PatchPath,
	string PatchTarget);

/// <summary>A started target: how a client reaches and trusts it.</summary>
/// <param name="Target">The device target, with its credentials.</param>
/// <param name="ServerPin">The pin of the certificate that the server presents.</param>
/// <param name="RootPath">The path of the RESTCONF root, or <see langword="null"/> to discover it.</param>
/// <param name="Mode">How the client authenticates.</param>
/// <param name="Secrets">The texts that must appear in no audit event, transcript entry or log.</param>
/// <param name="Lab">What is torn down when the class is done.</param>
internal sealed record RestConfLiveNode(
	DeviceTarget Target,
	string ServerPin,
	string? RootPath,
	RestConfAuthenticationMode Mode,
	IReadOnlyList<string> Secrets,
	IAsyncDisposable Lab);

/// <summary>
/// A RESTCONF server or device of the smoke tier, started once for a test class. Without a Docker engine, or without the image in the local image store, every test of the class is skipped with the
/// instructions; an image that is present and does not come up fails every test of the class. No image is pulled.
/// </summary>
public abstract class RestConfLiveTarget : IAsyncLifetime
{
	private static readonly TimeSpan _startDeadline = TimeSpan.FromMinutes(10);

	private readonly Lock _sync = new();

	private Task<RestConfLiveNode>? _node;

	/// <summary>Gets the image reference the target runs.</summary>
	/// <value>A reference of the local image store.</value>
	internal abstract string Image { get; }

	/// <summary>Gets how to put the image into the local image store.</summary>
	/// <value>One or two sentences for the skip reason.</value>
	internal abstract string Instructions { get; }

	/// <summary>Gets what the smoke rows read and write.</summary>
	/// <value>The model of the target.</value>
	internal abstract RestConfLiveModel Model { get; }

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		GC.SuppressFinalize(this);
		Task<RestConfLiveNode>? node;
		lock (_sync)
		{
			node = _node;
			_node = null;
		}

		// A start that skipped or failed disposed what it had started.
		if (node is null)
		{
			return;
		}

		await ((Task)node).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		if (node.IsCompletedSuccessfully)
		{
			RestConfLiveNode started = await node;
			await started.Lab.DisposeAsync();
		}
	}

	/// <summary>Gets the started target, starting it on the first call.</summary>
	/// <returns>The node.</returns>
	internal async Task<RestConfLiveNode> RequireAsync()
	{
		Task<RestConfLiveNode> node;
		lock (_sync)
		{
			_node ??= Task.Run(PrepareAsync, CancellationToken.None);
			node = _node;
		}

		return await node.WaitAsync(TestContext.Current.CancellationToken);
	}

	/// <summary>Starts the target on an image that is present.</summary>
	/// <param name="cancellationToken">A token that ends the start at its deadline.</param>
	/// <returns>The node.</returns>
	internal abstract Task<RestConfLiveNode> StartAsync(CancellationToken cancellationToken);

	/// <summary>Computes the pin of a certificate: the SHA-256 of its subject public key info, in base64.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <returns>The pin.</returns>
	internal static string PinOf(X509Certificate2 certificate) => Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));

	private static async Task<bool> ImageExistsAsync(string reference)
	{
		using DockerClient client = new DockerClientBuilder().Build();
		try
		{
			_ = await client.Images.InspectImageAsync(reference);
			return true;
		}
		catch (DockerImageNotFoundException)
		{
			return false;
		}
	}

	private async Task<RestConfLiveNode> PrepareAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(CancellationToken.None);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine is reachable.");
		Assert.SkipUnless(await ImageExistsAsync(Image), $"The image '{Image}' is not in the local image store, and this tier never pulls. {Instructions}");

		using CancellationTokenSource limit = new(_startDeadline);
		return await StartAsync(limit.Token);
	}
}
