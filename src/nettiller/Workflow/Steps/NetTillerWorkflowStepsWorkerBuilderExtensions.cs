// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using GoldBull.NetTiller.Workflow.Steps.Internal;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Extension methods for registering the NetTiller network device steps with the workflow engine's worker builder.
/// </summary>
/// <remarks>
/// <para>
/// Registers <see cref="INetTillerCommandSteps"/>, <see cref="INetTillerConfigSteps"/>, and
/// <see cref="INetTillerFileSteps"/> implementations with the DI container and discovers their annotated step
/// methods for the workflow worker. Supports keyed and non-keyed registration for multi-domain scenarios: a keyed
/// registration determines which set of configured credentials a workflow reaches, since the runtime step name
/// is prefixed with the service key.
/// </para>
/// <para>
/// The registration also performs the Core registration for the same key, so a host that only calls this method has a working <see cref="INetTillerClient"/>;
/// a host that already called <c>AddNetTiller</c> for the same key (for example, for ASP.NET endpoints) shares its device leases and
/// credential domain without duplicate registrations. It registers no output parser: the host chooses how command output is parsed, with a template engine
/// (<c>UseTextExtractTemplates</c>) or with its own parser (<c>UseOutputParser</c>), and a host that does neither fails to start, with fixed text. The check is registered for the credential domain with <c>ValidateOnStart</c>, so it always runs when a host starts, whatever <c>validateOptionsOnStart</c> says (that argument is about the options of NetTiller only); a service provider that is built without a host never runs it. The check asks whether a parser is registered and resolves none, so a template provider that cannot be created fails at its first use and not at the start. Bind
/// <see cref="NetTillerOptions"/> and <see cref="NetTillerStepOptions"/> under the same name as the service key, or let the overload that
/// takes a configuration section name (<c>configurationSectionName:</c>) bind both from <c>&lt;section&gt;</c> and <c>&lt;section&gt;:Steps</c>.
/// </para>
/// <para>
/// It registers no driver either: the library alone knows the generic platform, so a host that registered no driver beyond the generic ones fails to start, with fixed text, and the host chooses the drivers it needs with the verbs of the drivers scope
/// (<c>ConfigureDrivers</c>: the <c>Add...Driver</c> verbs of the packages that supply them, or <c>AddDefaultDrivers</c>); the registration forces none of them. The check is registered once for the container, because the drivers are one set for every credential domain,
/// with <c>ValidateOnStart</c>, so it always runs when a host starts, and a service provider that is built without a host never runs it. It judges the driver registry that the container serves, so a registry that the application registered is judged as it is.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Register the steps for a specific credential domain (the host binds the options under the name "prod-core")
/// builder.AddNetTillerSteps("prod-core");
///
/// // Register the default (unkeyed) steps
/// builder.AddNetTillerSteps();
///
/// // Register the steps and bind NetTillerOptions from "NetTiller" and NetTillerStepOptions from "NetTiller:Steps"
/// builder.AddNetTillerSteps(configurationSectionName: "NetTiller", serviceKey: "prod-core", validateOptionsOnStart: true);
/// </code>
/// </example>
/// <seealso cref="IWorkflowWorkerBuilder"/>
/// <seealso cref="NetTillerStepOptions"/>
/// <seealso cref="NetTillerOptions"/>
public static class NetTillerWorkflowStepsWorkerBuilderExtensions
{
	// The service keys whose steps this verb registered, for each worker builder. The engine keeps its catalog of steps in the builder and refuses a name and version that is registered twice when the worker is built,
	// so a second call for one key on one builder must not register the steps again; the registrations with the container are TryAdd and need no mark.
	private static readonly ConditionalWeakTable<IWorkflowWorkerBuilder, HashSet<string?>> _registered = new();

	/// <summary>
	/// Registers the NetTiller command, configuration, and file steps with the workflow worker builder.
	/// </summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> instance to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection, selecting a distinct <see cref="NetTillerOptions"/> and <see cref="NetTillerStepOptions"/> credential domain.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="serviceKey"/> contains a slash (<c>/</c>), which separates the segments of a step name: the Core registration refuses the key before anything is registered.</exception>
	/// <remarks>
	/// <para>
	/// This overload binds nothing: the host configures <see cref="NetTillerOptions"/> and <see cref="NetTillerStepOptions"/> itself, under
	/// the name of <paramref name="serviceKey"/> (unnamed without one). A single string argument is the <paramref name="serviceKey"/>, never a
	/// configuration section; to bind the options from configuration use
	/// <see cref="AddNetTillerSteps(IWorkflowWorkerBuilder, string, string?, bool)"/> and name its <c>configurationSectionName</c> argument.
	/// </para>
	/// <para>
	/// Repeating the call for the same <paramref name="serviceKey"/> (a blank key is no key) on the same worker builder registers no step a second time, because the engine refuses a name and version that is registered twice; another service key,
	/// or another worker builder, registers its own steps. The key is marked only after every step was registered: a call that throws before it registered anything leaves no mark, so a later call registers the steps; after a throw part way through, the steps registered so far stay
	/// on the builder and a retry is not promised, because it would register them a second time.
	/// </para>
	/// <para>
	/// The Core registration made here is not returned, so it cannot be customized through this call. Customize it with a separate
	/// <c>services.AddNetTiller(...)</c> call (registrations of the same key are merged, and <c>ConfigureDrivers</c> customizations, for
	/// example a <c>LinuxDriver</c> with a <c>RunningConfigCommand</c>, apply to the one driver registry that every credential domain shares).
	/// The same separate call selects the session protocol of the credential domain: <c>UseSshProtocol</c> for SSH or <c>UseTelnetProtocol</c> for Telnet, which Core
	/// refuses unless its options allow it. Without a transport a device cannot be reached.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddNetTillerSteps(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The Core registration for this key: TryAdd*, no configuration binding (the host binds the options). The named arguments
		// matter: AddNetTiller has an overload taking a configuration section name, and a null literal would be ambiguous.
		_ = builder.Services.AddNetTiller(configure: null, serviceKey: serviceKey);

		// The steps need a parser, and the host chooses it: a template engine or its own parser. The check is validated when a host starts, whatever validateOptionsOnStart says.
		OutputParserRequirement.Add(builder.Services, serviceKey);

		// The steps need a driver beyond the generic ones, and the host chooses it with a verb of the drivers scope. The check is for the container and is validated when a host starts, whatever validateOptionsOnStart says.
		DriverRequirement.Add(builder.Services);

		NetTillerStepRegistration.AddStepServices(builder.Services, serviceKey);

		return AddWorkerStepsOnce(builder, serviceKey);
	}

	/// <summary>
	/// Registers the NetTiller command, configuration, and file steps and binds their options from a configuration section.
	/// </summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> instance to configure.</param>
	/// <param name="configurationSectionName">The configuration section of <see cref="NetTillerOptions"/>, for example <c>NetTiller</c>; <see cref="NetTillerStepOptions"/> binds from its <c>Steps</c> child, for example <c>NetTiller:Steps</c>.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection. It is also the name of both options instances. Blank means the default registration.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, an invalid <see cref="NetTillerOptions"/> or <see cref="NetTillerStepOptions"/> instance fails application start instead of the first use.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="configurationSectionName"/> is <see langword="null"/> or blank, or <paramref name="serviceKey"/> contains a slash (<c>/</c>), which separates the segments of a step name: the Core registration refuses the key before anything is registered.</exception>
	/// <remarks>
	/// <para>
	/// Does everything <see cref="AddNetTillerSteps(IWorkflowWorkerBuilder, string?)"/> does, and binds the two option types under the
	/// name of <paramref name="serviceKey"/>: <see cref="NetTillerOptions"/> from <paramref name="configurationSectionName"/> (through the Core
	/// registration, exactly as <c>AddNetTiller(configurationSectionName, serviceKey, validateOptionsOnStart)</c> does) and
	/// <see cref="NetTillerStepOptions"/> from <c>&lt;section&gt;:Steps</c>. The container must provide <c>IConfiguration</c>, which every ASP.NET
	/// Core and Generic Host application does. Start-up validation uses <c>ValidateOnStart</c> of <c>Microsoft.Extensions.Options</c>, so a host
	/// that runs it (the Generic Host does) fails to start with an <c>OptionsValidationException</c> listing every problem of the invalid
	/// options type, or, when both option types are invalid, an <see cref="AggregateException"/> that holds one such exception for each.
	/// </para>
	/// <para>
	/// A call with one string argument, <c>AddNetTillerSteps("NetTiller")</c>, binds to the <see cref="AddNetTillerSteps(IWorkflowWorkerBuilder, string?)"/>
	/// overload and means <c>serviceKey: "NetTiller"</c>: name the argument (<c>configurationSectionName: "NetTiller"</c>) to bind a section. For a
	/// credential domain with a service key the section is usually <c>NetTiller:&lt;key&gt;</c>.
	/// </para>
	/// <para>
	/// The Core registration made here is not returned, so it cannot be customized through this call; see the remarks of the overload without a
	/// section name for how to customize it with a separate <c>AddNetTiller</c> call.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddNetTillerSteps(
		this IWorkflowWorkerBuilder builder,
		string configurationSectionName,
		string? serviceKey = null,
		bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionName);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		// Core binds NetTillerOptions from the section (name == key) and validates it on start when asked; the step registration below
		// finds it through TryAdd* and adds the client and the steps.
		builder.Services.AddNetTiller(configurationSectionName, key, validateOptionsOnStart);

		OptionsBuilder<NetTillerStepOptions> stepOptions = key is null
			? builder.Services.AddOptions<NetTillerStepOptions>()
			: builder.Services.AddOptions<NetTillerStepOptions>(key);
		stepOptions.BindConfiguration($"{configurationSectionName}:Steps");
		if (validateOptionsOnStart)
		{
			stepOptions.ValidateOnStart();
		}

		// The named argument makes the overload without a section name the only applicable one.
		return builder.AddNetTillerSteps(serviceKey: key);
	}

	// The table of step interfaces lives in the registration: every interface is registered with the worker builder there, and the last call's return value is the one that carries all registrations forward. The mark of the
	// service key is written after the registration, so a call that threw before it registered anything leaves no mark behind; a call that threw part way keeps what it registered.
	private static IWorkflowWorkerBuilder AddWorkerStepsOnce(IWorkflowWorkerBuilder builder, string? serviceKey)
	{
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		HashSet<string?> registered = _registered.GetOrCreateValue(builder);
		lock (registered)
		{
			if (registered.Contains(key))
			{
				return builder;
			}

			IWorkflowWorkerBuilder carried = NetTillerStepRegistration.AddWorkerSteps(builder, key);
			_ = registered.Add(key);
			return carried;
		}
	}
}
