// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Internal;

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register the SAP GUI scripting library.
/// </summary>
/// <remarks>
/// <para>
/// Every registration uses <c>TryAdd*</c> semantics, so a host may pre-register its own <see cref="ISapGuiConnector"/> or collaborator, and repeated calls add no duplicate
/// descriptors. <see cref="TimeProvider"/> and <see cref="ILoggerFactory"/> are not registered here; the library uses a registered instance when the host provides one and
/// <see cref="TimeProvider.System"/> or no logging otherwise.
/// </para>
/// </remarks>
public static class SapGuiScriptingServiceCollectionExtensions
{
	/// <summary>
	/// Registers the SAP GUI scripting connector, its options, and the optional STA dispatcher.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="configure">An optional callback that configures <see cref="SapGuiScriptingOptions"/>.</param>
	/// <returns>The <paramref name="services"/> instance so that calls can be chained.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The options are validated when the host starts: a <see cref="SapGuiScriptingOptions.SupportedVersions"/> range wider than the validated releases, and invalid timing
	/// values, fail startup with an <see cref="OptionsValidationException"/>. A missing or unsupported SAP GUI surfaces on <see cref="ISapGuiConnector.Connect"/>, not here.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddSapGuiScripting(options =&gt; options.SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(8, 10), new SapGuiVersion(8, 10)));
	/// </code>
	/// </example>
	public static IServiceCollection AddSapGuiScripting(this IServiceCollection services, Action<SapGuiScriptingOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		bool alreadyRegistered = services.Any(static descriptor =>
			descriptor.ServiceType == typeof(IValidateOptions<SapGuiScriptingOptions>) && descriptor.ImplementationType == typeof(SapGuiScriptingOptionsValidator));

		OptionsBuilder<SapGuiScriptingOptions> builder = services.AddOptions<SapGuiScriptingOptions>();
		if (configure is not null)
		{
			builder.Configure(configure);
		}

		if (!alreadyRegistered)
		{
			builder.ValidateOnStart();
		}

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SapGuiScriptingOptions>, SapGuiScriptingOptionsValidator>());
		services.TryAddSingleton<ISapGuiRotAccessor, SapGuiRotAccessor>();
		services.TryAddSingleton<IComDispatcher>(static provider => new ComDispatcher(
			provider.GetRequiredService<IOptions<SapGuiScriptingOptions>>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			GetLoggerFactory(provider).CreateLogger<ComDispatcher>()));
		services.TryAddSingleton<ISapGuiConnector>(static provider => new SapGuiScriptingConnector(
			provider.GetRequiredService<IComDispatcher>(),
			provider.GetRequiredService<ISapGuiRotAccessor>(),
			provider.GetRequiredService<IOptions<SapGuiScriptingOptions>>(),
			provider.GetService<TimeProvider>(),
			GetLoggerFactory(provider)));
		services.TryAddSingleton<ISapGuiStaDispatcher>(static provider => new SapGuiStaDispatcher(GetLoggerFactory(provider).CreateLogger<SapGuiStaDispatcher>()));
		services.TryAddSingleton<ISapGuiAsyncConnector>(static provider => new SapGuiAsyncConnector(
			provider.GetRequiredService<ISapGuiConnector>(),
			provider.GetRequiredService<ISapGuiStaDispatcher>()));

		return services;
	}

	private static ILoggerFactory GetLoggerFactory(IServiceProvider provider) => provider.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance;
}
