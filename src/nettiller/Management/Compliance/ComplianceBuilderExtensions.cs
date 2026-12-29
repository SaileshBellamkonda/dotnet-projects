// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Extension methods on the NetTiller builder that add compliance rule packs and scan sinks.
/// </summary>
/// <remarks>
/// <para>
/// The packs and sinks belong to the builder: they are keyed services under its name, and services without a key for the builder without one. A host resolves them
/// with <c>GetKeyedServices</c> and that name.
/// </para>
/// </remarks>
public static class ComplianceBuilderExtensions
{
	internal const string OWNER = "GoldBull.NetTiller.Management.Compliance";

	internal const string PACK_SEAM = "compliance-rule-pack";

	internal const string SINK_SEAM = "compliance-scan-sink";

	/// <summary>Adds the rule pack of a file.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="path">The absolute path of the file. Its directory is the root that the file is confined to.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is not an absolute path, or another pack of the same id is registered.</exception>
	/// <exception cref="IOException">Thrown with fixed text when the file cannot be read.</exception>
	/// <exception cref="InvalidDataException">Thrown when the content is not a rule pack.</exception>
	/// <remarks>
	/// The file is read once, by this call. The pack is checked at once, and again when the host starts, then with the redaction patterns of the archive options of
	/// this builder.
	/// </remarks>
	public static INetTillerBuilder AddComplianceRulePack(this INetTillerBuilder builder, string path)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		if (!Path.IsPathFullyQualified(path) || Path.GetDirectoryName(path) is not { Length: > 0 } root || Path.GetFileName(path) is not { Length: > 0 } file)
		{
			throw new ArgumentException("The rule pack must be the absolute path of a file.", nameof(path));
		}

		return Add(builder, ComplianceRulePackLoader.ReadFile(root, file));
	}

	/// <summary>Adds the rule pack of a stream, which is read before the call returns.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="stream">The JSON of the pack. The caller disposes it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when another pack of the same id is registered.</exception>
	/// <exception cref="InvalidDataException">Thrown when the content is not a rule pack.</exception>
	/// <remarks>The pack is checked at once, and again when the host starts, then with the redaction patterns of the archive options of this builder.</remarks>
	public static INetTillerBuilder AddComplianceRulePack(this INetTillerBuilder builder, Stream stream)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(stream);

		return Add(builder, ComplianceRulePackLoader.ReadBounded(stream));
	}

	/// <summary>Adds a sink that receives the results of scans. A host can add several; one type is added once.</summary>
	/// <typeparam name="TSink">The type of the sink, which the container creates once.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static INetTillerBuilder AddComplianceScanSink<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSink>(this INetTillerBuilder builder)
		where TSink : class, IComplianceScanSink
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, OWNER, SINK_SEAM, FeatureNames.OfType(typeof(TSink)), FeatureScope.Domain))
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor.KeyedSingleton<IComplianceScanSink, TSink>(builder.Name));
		}

		return builder;
	}

	/// <summary>Adds a <see cref="JsonFileComplianceScanSink"/> that writes into a directory.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="directory">The absolute path of the directory.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="directory"/> is not an absolute path.</exception>
	/// <remarks>A builder has one file sink: a later call gives it the new directory.</remarks>
	public static INetTillerBuilder AddComplianceJsonFileSink(this INetTillerBuilder builder, string directory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// Checks the path now; the container makes the sink that it keeps, with its logger.
		_ = new JsonFileComplianceScanSink(directory);

		_ = FeatureOperations.Add(builder, OWNER, SINK_SEAM, FeatureNames.OfType(typeof(JsonFileComplianceScanSink)), FeatureScope.Domain);
		IServiceCollection services = builder.Services;
		string? key = builder.Name;
		bool registered = services.Any(descriptor => descriptor.ServiceType == typeof(JsonFileSinkDirectory) && Equals(descriptor.ServiceKey, key));

		// The last directory wins, and the one sink of the builder reads it when the container makes it.
		_ = services.AddKeyedSingleton(key, new JsonFileSinkDirectory(directory));
		if (!registered)
		{
			_ = services.AddKeyedSingleton<IComplianceScanSink>(
				key,
				(provider, _) => new JsonFileComplianceScanSink(
					provider.GetRequiredKeyedService<JsonFileSinkDirectory>(key).Path,
					provider.GetService<ILogger<JsonFileComplianceScanSink>>()));
		}

		return builder;
	}

	private static INetTillerBuilder Add(INetTillerBuilder builder, byte[] content)
	{
		// Refuses a wrong pack in the call that added it.
		ComplianceRulePack pack = Load(content);
		IServiceCollection services = builder.Services;
		string? key = builder.Name;

		ComplianceRulePackRegistration? existing = services
			.Where(descriptor => descriptor.ServiceType == typeof(ComplianceRulePackRegistration) && Equals(descriptor.ServiceKey, key))
			.Select(static descriptor => (ComplianceRulePackRegistration?)(descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance))
			.FirstOrDefault(registered => string.Equals(registered?.Id, pack.Id, StringComparison.OrdinalIgnoreCase));
		if (existing is not null)
		{
			return string.Equals(existing.Sha256, pack.Sha256, StringComparison.Ordinal)
				? builder
				: throw new ArgumentException("Another compliance rule pack of the same id is registered.", nameof(content));
		}

		_ = FeatureOperations.Add(builder, OWNER, PACK_SEAM, pack.Id, FeatureScope.Domain);
		_ = services.AddKeyedSingleton(key, new ComplianceRulePackRegistration(pack.Id, pack.Sha256, content));

		string optionsName = key ?? Options.DefaultName;
		_ = services.AddKeyedSingleton(
			key,
			(provider, _) => Load(content, provider.GetRequiredService<IOptionsMonitor<ConfigArchiveOptions>>().Get(optionsName)));
		_ = services.AddOptions<ComplianceRulePackCheck>(optionsName)
			.Validate<IServiceProvider>((_, provider) => provider.GetKeyedServices<ComplianceRulePack>(key).All(static built => built is not null))
			.ValidateOnStart();
		return builder;
	}

	private static ComplianceRulePack Load(byte[] content, ConfigArchiveOptions? archive = null)
	{
		using MemoryStream stream = new(content, writable: false);
		return ComplianceRulePackLoader.Load(stream, archive);
	}
}
