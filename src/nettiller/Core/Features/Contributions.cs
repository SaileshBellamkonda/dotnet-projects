// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The registration of the work that a package contributes to an engine: the one call that checks the name policy, keeps the ledgers that tell two packages apart, calls the engine, and records the registration only after the engine accepted it.
/// </summary>
/// <remarks>
/// <para>
/// NetTiller.Core knows no engine. A package registers its steps, workflows, activities and orchestrations with the engine of its own, and wraps that call in <see cref="TryRegister"/>, which decides whether the call is made and what it means:
/// the first call of a registration is made and recorded; a repeat of the same registration is not made and returns <see langword="false"/>; a registration that breaks the name policy of <see cref="ContributedNames"/>, or that clashes with
/// another package, throws and records nothing, so a host finds the problem at start-up and not when the engine is built, and the message names both packages.
/// </para>
/// <para>
/// A service collection has three ledgers, each kept where the thing it protects lives. <b>For each scope and kind</b> (the builder of a worker of the workflow engine, or the collection itself for the durable task engine) the ledger holds the
/// final name and version of each registration with its owner, compared ordinally as the engine compares them, because that is the catalog the engine builds; a step and a workflow of one name do not clash. <b>For the collection</b> the ledger
/// holds the operation that each step and activity is metered under with the name it came from, because the instruments of the collection are shared by all its workers: two names that differ and derive one operation are refused, in one package or
/// across packages and workers, while versions of one name, one name in several credential domains, and a step and an activity of one name share an operation by design. <b>For the collection</b> the ledger also holds the owner of each pack, and
/// a second owner for a pack is refused, so that a package cannot register names under the pack of another.
/// </para>
/// <para>
/// The registration is atomic. One lock for each collection covers the check of the ledgers, the call of the engine and the record, so two callers of one collection see each other's registrations whole or not at all; the ledger of a collection is
/// found or made without a race. Nothing is recorded unless the engine call returned: an exception from it reaches the caller as it is and leaves the ledgers as they were. The engine call must not call <see cref="TryRegister"/> for the same
/// collection, which is refused. Either engine can throw after it registered part of the work of one call: the workflow engine refuses a step that another registration holds at the call that registers that step, after the steps before it were
/// registered, and the durable task engine can throw after some of its activities were registered. In both cases only the absence of a claim holds and the work registered before the throw stays with the engine, and since a registration error
/// aborts start-up a corrected retry in the same process is not promised.
/// </para>
/// <para>
/// The ledgers are held by the core for the collection and are not a service in it: a registration adds nothing to the service collection and writes nothing to the feature log. The collection is configure-time state, so the ledgers live as long as it does.
/// </para>
/// </remarks>
public static class Contributions
{
	private const string REENTRY = "A registration cannot start another contribution while it runs; register before it or after it.";

	private const string NO_NAMES = "A contribution must name at least one name and version.";

	private const string MISSING_VALUE = "Every entry of the names must hold a name and a version.";

	private const string DOMAIN_KEY = "The credential domain key of a contributed registration must not be blank, must not contain '/', and must not be a name that first-party steps, activities and workflows reserve.";

	private static readonly ConditionalWeakTable<IServiceCollection, Ledger> _ledgers = new();

	private static readonly ConditionalWeakTable<IServiceCollection, Ledger>.CreateValueCallback _createLedger = static _ => new Ledger();

	/// <summary>Registers the work of a package with an engine once, after the name policy and the ledgers have accepted it.</summary>
	/// <param name="services">The service collection that holds the ledgers of the registrations: the collection the engine is composed in.</param>
	/// <param name="scope">The object the engine keeps its catalog in: the builder of a worker for the workflow engine, the service collection itself for the durable task engine. It is told apart by reference.</param>
	/// <param name="kind">The kind of the work that is registered.</param>
	/// <param name="pack">The pack of the package, see <see cref="ContributedNames"/>.</param>
	/// <param name="owner">The owner of the package: a constant, the full name of its assembly, in the name grammar of the feature model (one to 64 letters, digits, dots, hyphens or underscores).</param>
	/// <param name="credentialDomain">The service key of the credential domain the work is registered for, or <see langword="null"/> for the default domain: not blank, with no slash, and not a name that first-party work reserves. A step and an activity are registered under it.</param>
	/// <param name="contract">The contract type that the work is registered through; a package registers one contract once for a credential domain and a scope.</param>
	/// <param name="names">The names and versions of the work, as the attributes declare them, without a service key.</param>
	/// <param name="register">The call of the engine; it runs under the lock of the collection, once, and must not call this method for the same collection.</param>
	/// <returns><see langword="true"/> when the work was registered by this call; <see langword="false"/> when the same registration (the scope, kind, pack, credential domain and contract) was made before, in which case the engine is not called.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/>, <paramref name="scope"/>, <paramref name="pack"/>, <paramref name="owner"/>, <paramref name="contract"/>, <paramref name="names"/> or <paramref name="register"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="ContributionKind"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not in the name grammar; <paramref name="pack"/> is
	/// malformed or reserved; <paramref name="credentialDomain"/> is blank, holds a slash or is a reserved word;
	/// <paramref name="names"/> is empty, has an entry without a name or a version, or has a name that breaks the name
	/// policy (the message holds the position of the name and the problems of the policy). The messages are fixed
	/// text.</exception>
	/// <exception cref="InvalidOperationException">Another owner holds the pack, a final name and version of the kind is
	/// held in the scope, or two names derive one operation (each message names both packages); or this method was called
	/// from <paramref name="register"/> for the same collection.</exception>
	/// <remarks>
	/// <para>
	/// Contributions that do not pass are refused whole: no name, no pack and no operation of a refused call is recorded, and no engine call is made. A repeat of a registration returns <see langword="false"/> whatever names it carries, once the owner
	/// of the pack has been checked; two contracts that claim one name in one scope are a clash and not a repeat.
	/// </para>
	/// <para>
	/// The final name of a step and an activity is the name under the service key (<see cref="ContributedNames.FinalName"/>); a workflow and an orchestration are registered under their name, so the same workflow registered for two credential
	/// domains of one scope clashes, and the same step does not. The operation of a step and an activity is <see cref="ContributedNames.OperationFor"/> of the name, and does not depend on the key.
	/// </para>
	/// </remarks>
	public static bool TryRegister(
		IServiceCollection services,
		object scope,
		ContributionKind kind,
		string pack,
		string owner,
		string? credentialDomain,
		Type contract,
		IReadOnlyList<(string Name, string Version)> names,
		Action register)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(contract);
		ArgumentNullException.ThrowIfNull(names);
		ArgumentNullException.ThrowIfNull(register);

		if (!Enum.IsDefined(kind))
		{
			throw new ArgumentOutOfRangeException(nameof(kind), "The kind of a contribution is not a member of its enumeration.");
		}

		FeatureNames.Require(owner, nameof(owner));

		if (ContributedNames.PackProblem(pack) is { } packProblem)
		{
			throw new ArgumentException(packProblem, nameof(pack));
		}

		if (!ContributedNames.IsDomainKey(credentialDomain))
		{
			throw new ArgumentException(DOMAIN_KEY, nameof(credentialDomain));
		}

		if (names.Count == 0)
		{
			throw new ArgumentException(NO_NAMES, nameof(names));
		}

		for (int index = 0; index < names.Count; index++)
		{
			(string name, string version) = names[index];
			if (name is null || version is null)
			{
				throw new ArgumentException(MISSING_VALUE, nameof(names));
			}

			IReadOnlyList<string> problems = ContributedNames.Validate(pack, name, version);
			if (problems.Count > 0)
			{
				throw new ArgumentException($"The name at position {index} of the list is refused. {string.Join(' ', problems)}", nameof(names));
			}
		}

		return _ledgers.GetValue(services, _createLedger).TryRegister(scope, kind, pack, owner, credentialDomain, contract, names, register);
	}

	private static string KindWord(ContributionKind kind) => kind switch
	{
		ContributionKind.Step => "step",
		ContributionKind.Workflow => "workflow",
		ContributionKind.Activity => "activity",
		_ => "orchestration",
	};

	// The ledgers of one service collection, behind one lock: the owner of each pack and the operations of the collection, and the catalog of each scope.
	private sealed class Ledger
	{
		private readonly Lock _gate = new();

		private readonly Dictionary<string, string> _packOwners = new(StringComparer.Ordinal);

		private readonly Dictionary<string, (string Name, string Owner)> _operations = new(StringComparer.Ordinal);

		private readonly Dictionary<object, Catalog> _catalogs = new(ReferenceEqualityComparer.Instance);

		internal bool TryRegister(
			object scope,
			ContributionKind kind,
			string pack,
			string owner,
			string? credentialDomain,
			Type contract,
			IReadOnlyList<(string Name, string Version)> names,
			Action register)
		{
			if (_gate.IsHeldByCurrentThread)
			{
				throw new InvalidOperationException(REENTRY);
			}

			lock (_gate)
			{
				if (_packOwners.TryGetValue(pack, out string? holder) && !string.Equals(holder, owner, StringComparison.Ordinal))
				{
					throw new InvalidOperationException($"The pack '{pack}' is registered by the package '{holder}' and cannot also be registered by the package '{owner}'.");
				}

				(ContributionKind, string, string?, Type) marker = (kind, pack, credentialDomain, contract);
				bool known = _catalogs.TryGetValue(scope, out Catalog? catalog);
				if (known && catalog!.Markers.Contains(marker))
				{
					return false;
				}

				(Dictionary<(string Name, string Version), string> pendingNames, Dictionary<string, (string Name, string Owner)> pendingOperations) = Check(catalog, kind, owner, credentialDomain, names);

				register();

				_ = _packOwners.TryAdd(pack, owner);
				if (!known)
				{
					catalog = new Catalog();
					_catalogs.Add(scope, catalog);
				}

				_ = catalog!.Markers.Add(marker);
				foreach (KeyValuePair<(string Name, string Version), string> entry in pendingNames)
				{
					catalog.Names.Add((kind, entry.Key.Name, entry.Key.Version), entry.Value);
				}

				foreach (KeyValuePair<string, (string Name, string Owner)> entry in pendingOperations)
				{
					_operations.Add(entry.Key, entry.Value);
				}

				return true;
			}
		}

		// Checks every name against the ledgers and against the names before it in the call, and returns what the call would record; nothing is written to a ledger here.
		private (Dictionary<(string Name, string Version), string> Names, Dictionary<string, (string Name, string Owner)> Operations) Check(
			Catalog? catalog,
			ContributionKind kind,
			string owner,
			string? credentialDomain,
			IReadOnlyList<(string Name, string Version)> names)
		{
			bool metered = kind is ContributionKind.Step or ContributionKind.Activity;
			Dictionary<(string Name, string Version), string> pendingNames = [];
			Dictionary<string, (string Name, string Owner)> pendingOperations = new(StringComparer.Ordinal);

			foreach ((string name, string version) in names)
			{
				string finalName = metered ? ContributedNames.FinalName(credentialDomain, name) : name;
				(string, string) key = (finalName, version);
				if ((catalog is not null && catalog.Names.TryGetValue((kind, finalName, version), out string? firstOwner)) || pendingNames.TryGetValue(key, out firstOwner))
				{
					string shown = metered && !string.IsNullOrWhiteSpace(credentialDomain) ? $"{ContributedNames.Shown(credentialDomain)}/{name}" : name;
					throw new InvalidOperationException($"The {KindWord(kind)} '{shown}' (version '{version}') is contributed twice: by the package '{firstOwner}' and by the package '{owner}'. Rename one of them, or register only one.");
				}

				pendingNames.Add(key, owner);

				if (metered)
				{
					string operation = ContributedNames.OperationFor(name);
					if (_operations.TryGetValue(operation, out (string Name, string Owner) held) || pendingOperations.TryGetValue(operation, out held))
					{
						if (!string.Equals(held.Name, name, StringComparison.Ordinal))
						{
							throw new InvalidOperationException($"The names '{held.Name}' and '{name}' map to the same telemetry operation '{operation}', contributed by the package '{held.Owner}' and by the package '{owner}'. Rename one of them.");
						}
					}
					else
					{
						pendingOperations.Add(operation, (name, owner));
					}
				}
			}

			return (pendingNames, pendingOperations);
		}
	}

	// What one scope holds: the registrations that were made (the marker of each) and the final names and versions of each kind with their owners.
	private sealed class Catalog
	{
		internal HashSet<(ContributionKind Kind, string Pack, string? Domain, Type Contract)> Markers { get; } = [];

		internal Dictionary<(ContributionKind Kind, string Name, string Version), string> Names { get; } = [];
	}
}
