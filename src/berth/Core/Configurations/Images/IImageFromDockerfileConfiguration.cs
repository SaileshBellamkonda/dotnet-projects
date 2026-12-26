// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Collections.Generic;

	using GoldBull.Berth.Images;
	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <summary>
	/// An image configuration.
	/// </summary>
	[PublicAPI]
	public interface IImageFromDockerfileConfiguration : IResourceConfiguration<ImageBuildParameters>
	{
		/// <summary>
		/// Gets a value indicating whether Testcontainers removes an existing image or not.
		/// </summary>
		bool? DeleteIfExists { get; }

		/// <summary>
		/// Gets the context directory.
		/// </summary>
		string? ContextDirectory { get; }

		/// <summary>
		/// Gets the Dockerfile.
		/// </summary>
		string Dockerfile { get; }

		/// <summary>
		/// Gets the Dockerfile directory.
		/// </summary>
		string DockerfileDirectory { get; }

		/// <summary>
		/// Gets the target.
		/// </summary>
		string? Target { get; }

		/// <summary>
		/// Gets the platform to build the image for.
		/// </summary>
		string? Platform { get; }

		/// <summary>
		/// Gets the image.
		/// </summary>
		IImage Image { get; }

		/// <summary>
		/// Gets the image build policy.
		/// </summary>
		/// <remarks>
		/// The policy gets null if the engine does not have the image.
		/// </remarks>
		Func<ImageInspectResponse?, bool> ImageBuildPolicy { get; }

		/// <summary>
		/// Gets a list of build arguments.
		/// </summary>
		IReadOnlyDictionary<string, string> BuildArguments { get; }
	}
}
