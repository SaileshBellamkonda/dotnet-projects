// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// The checks that the registration of contributed activities and orchestrations makes against the engine, which the contribution registry of the core cannot make because it knows no engine.
/// </summary>
/// <remarks>
/// <para>
/// The engine does not refuse a name and version that is registered twice when it is registered: <c>AddActivity</c> and <c>AddOrchestration</c> append a creator to the service collection, and the engine keeps every creator and refuses the
/// pile when the worker is built, at the start of the host, with a message that names no package. The checks here run inside the registration, before the engine is called, and read the creators that are already in the collection, whoever
/// registered them. The engine keys a registration by the name, an underscore and the version, compares the key by ordinal comparison (<c>Sample/Echo</c> and <c>sample/Echo</c> are two registrations), and the checks do the same.
/// </para>
/// </remarks>
internal static class ContributedRegistrations
{
	private const string NOT_AN_ORCHESTRATION = "The type is not a durable task orchestration: it does not derive from TaskOrchestration.";

	private const string NOT_CONCRETE = "The orchestration type must be a concrete class.";

	private const string NO_OWN_ATTRIBUTE = "The orchestration type must carry its own [Orchestration] attribute with a name and a version; an attribute that only a base class carries does not count.";

	private const int MAX_SHOWN_KEY_LENGTH = 64;

	private const string NO_NAME_OR_VERSION = "The [Orchestration] attribute of the type must hold a name and a version.";

	/// <summary>
	/// Reads the names and versions of the activities of an interface and of the interfaces it extends, the way the engine registers them.
	/// </summary>
	/// <param name="contract">The interface whose methods carry <c>[Activity]</c> attributes.</param>
	/// <returns>The name and version of each annotated method, as the attribute declares them (without a service key), in the order of the methods; <see langword="null"/> parts are kept so that the registry refuses them.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="contract"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<(string Name, string Version)> ReadActivities(Type contract)
	{
		ArgumentNullException.ThrowIfNull(contract);

		List<(string Name, string Version)> names = [];
		// The same methods as AddAnnotatedActivitiesFromInterface registers, so that none escapes the checks
		foreach (MethodInfo method in contract.GetInterfaces().Prepend(contract).SelectMany(static type => type.GetMethods()))
		{
			if (method.GetCustomAttribute<ActivityAttribute>() is { } attribute)
			{
				names.Add((attribute.Name!, attribute.Version!));
			}
		}

		return names;
	}

	/// <summary>
	/// Reads the name and version of an orchestration class from its own attribute, and refuses a class that the engine would not run under that name.
	/// </summary>
	/// <param name="type">The class to register.</param>
	/// <returns>The name and version of the attribute that the class itself carries.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="type"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><paramref name="type"/> is abstract (an interface is abstract), does not derive from <see cref="TaskOrchestration"/>, does not carry its own <c>[Orchestration]</c> attribute, or the attribute holds no name or no version.</exception>
	/// <remarks>
	/// The attribute is read without inheritance, as the registration of the ServiceNow product reads it: a class is registered under the attribute that it carries itself, and an attribute that only a base class carries does not
	/// count, so that a class derived from a class that carries one is not registered under the name of its base by accident.
	/// </remarks>
	public static (string Name, string Version) ReadOrchestration(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		if (type.IsAbstract)
		{
			throw new InvalidOperationException(NOT_CONCRETE);
		}

		if (!typeof(TaskOrchestration).IsAssignableFrom(type))
		{
			throw new InvalidOperationException(NOT_AN_ORCHESTRATION);
		}

		OrchestrationAttribute attribute = type.GetCustomAttribute<OrchestrationAttribute>(inherit: false) ?? throw new InvalidOperationException(NO_OWN_ATTRIBUTE);
		return attribute.Name is { } name && attribute.Version is { } version ? (name, version) : throw new InvalidOperationException(NO_NAME_OR_VERSION);
	}

	/// <summary>
	/// Checks the orchestration classes of a call before any of them is registered, so that a call that is refused registers nothing.
	/// </summary>
	/// <param name="services">The service collection that holds the creators of the engine and, for the core, the records of its registrations.</param>
	/// <param name="pack">The pack of the package.</param>
	/// <param name="owner">The package that registers.</param>
	/// <param name="entries">The classes of the call, each with the name and version of the attribute that it carries itself.</param>
	/// <returns>The classes to register, in the order of the call: those that no earlier call registered, each once.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The owner, the pack, or the name or version of a class breaks the policy of the core; the message is the one of the core.</exception>
	/// <exception cref="InvalidOperationException">
	/// Another owner holds the pack; a class clashes with the registration of an earlier call (the message names both packages); two classes of the call claim one name and version (the message names the package twice); or a creator of the
	/// collection holds the name and version of a class (the message says another package or the host).
	/// </exception>
	/// <remarks>
	/// <para>
	/// The checks of the core are made through its registry, with a call of the engine that stops the registration: the registry checks the arguments and the name policy, finds a clash with an earlier registration and tells a repeat from a
	/// registration that was not made, and an engine call that throws leaves its records as they were. Nothing is recorded by these calls and no creator is added to the collection.
	/// </para>
	/// <para>
	/// A name that another caller of the collection registers between this method and the registration of the classes is outside what the checks see.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<(Type Type, string Name, string Version)> CheckOrchestrations(IServiceCollection services, string pack, string owner, IEnumerable<(Type Type, string Name, string Version)> entries)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(entries);

		List<(Type Type, string Name, string Version)> accepted = [];
		HashSet<Type> types = [];
		HashSet<string> keys = new(StringComparer.Ordinal);
		foreach ((Type type, string name, string version) in entries)
		{
			// A class that is named twice in one call is one registration, as a repeat of it in a later call is.
			if (!types.Add(type) || !WouldRegister(services, pack, owner, type, name, version))
			{
				continue;
			}

			if (!keys.Add(EngineKey(name, version)))
			{
				throw new InvalidOperationException($"The orchestration '{name}' (version '{version}') is contributed twice: by the package '{owner}' and by the package '{owner}'. Rename one of them, or register only one.");
			}

			RejectRegistered<TaskOrchestration>(services, null, owner, [(name, version)]);
			accepted.Add((type, name, version));
		}

		return accepted;
	}

	/// <summary>
	/// Refuses an activity whose operation is one that the built-in activities of NetTiller are metered under.
	/// </summary>
	/// <param name="activityNames">The names of the activities as their attributes declare them; they have passed the name policy.</param>
	/// <exception cref="InvalidOperationException">An activity name derives an operation of <see cref="NetTillerOperations.Catalog"/>: the activity would be metered in the instruments of a built-in activity, and a failure of it would read as one.</exception>
	public static void RejectBuiltInOperations(IEnumerable<string> activityNames)
	{
		ArgumentNullException.ThrowIfNull(activityNames);

		foreach (string name in activityNames)
		{
			string operation = ContributedNames.OperationFor(name);
			if (NetTillerOperations.Find(operation) is not null)
			{
				throw new InvalidOperationException($"The activity '{name}' is metered as the operation '{operation}', which the built-in activities of NetTiller use. Rename it.");
			}
		}
	}

	/// <summary>
	/// Refuses a name and version that a creator in the service collection already holds.
	/// </summary>
	/// <typeparam name="T">The kind of work the engine registers: <see cref="TaskActivity"/> or <see cref="TaskOrchestration"/>.</typeparam>
	/// <param name="services">The service collection that holds the creators of the engine.</param>
	/// <param name="serviceKey">The service key of the credential domain, which prefixes the name of an activity; <see langword="null"/> for the default domain and for an orchestration, which is registered under its name.</param>
	/// <param name="owner">The package that registers.</param>
	/// <param name="names">The names and versions to register, as the attributes declare them.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A creator of the collection has the engine key of a name and version; the message names the package that registers and says that the other registrant is another package or the host, because a creator carries no owner.</exception>
	/// <remarks>The creators that two contributing packages register are told apart by the registry of the core, which names both packages; this check finds the others (the built-in registrations, the host, a registration of another product).</remarks>
	public static void RejectRegistered<T>(IServiceCollection services, string? serviceKey, string owner, IEnumerable<(string Name, string Version)> names)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(names);

		string word = typeof(T) == typeof(TaskActivity) ? "activity" : "orchestration";
		foreach ((string name, string version) in names)
		{
			string shown = typeof(T) == typeof(TaskActivity) && !string.IsNullOrWhiteSpace(serviceKey) ? $"{ShownKey(serviceKey)}/{name}" : name;
			string key = EngineKey(typeof(T) == typeof(TaskActivity) ? ContributedNames.FinalName(serviceKey, name) : name, version);
			foreach (ServiceDescriptor descriptor in services)
			{
				if (descriptor.ServiceType == typeof(ObjectCreator<T>)
					&& descriptor.ImplementationInstance is ObjectCreator<T> creator
					&& string.Equals(EngineKey(creator.Name, creator.Version), key, StringComparison.Ordinal))
				{
					throw new InvalidOperationException($"The {word} '{shown}' (version '{version}') is contributed twice: by the package '{owner}' and by another package or by the host. Rename one of them, or register only one.");
				}
			}
		}
	}

	// The key that the engine files a registration under.
	private static string EngineKey(string name, string version) => $"{name}_{version}";

	// Whether the registry of the core would make a registration of the class: false for a repeat of one that was made. A registration that the registry refuses throws its own exception. The engine call stops the registration, so that
	// nothing is recorded, and is told from the exceptions of the registry by reference.
	private static bool WouldRegister(IServiceCollection services, string pack, string owner, Type type, string name, string version)
	{
		InvalidOperationException stop = new("The registration stops before the engine is called.");
		try
		{
			_ = Contributions.TryRegister(services, services, ContributionKind.Orchestration, pack, owner, null, type, [(name, version)], () => throw stop);
			return false;
		}
		catch (InvalidOperationException caught) when (ReferenceEquals(caught, stop))
		{
			return true;
		}
	}

	// A service key is text that a host configured: a message repeats it as printable ASCII cut to a short length, as the messages of the core do.
	private static string ShownKey(string key)
		=> string.Create(Math.Min(key.Length, MAX_SHOWN_KEY_LENGTH), key, static (span, source) =>
		{
			for (int index = 0; index < span.Length; index++)
			{
				span[index] = source[index] is >= '!' and <= '~' ? source[index] : '?';
			}
		});
}
