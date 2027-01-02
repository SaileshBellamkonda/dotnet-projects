// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// The members that have to change together: a member with what it overrides and implements, and with its overrides and
/// implementations.
/// </summary>
internal static class MethodFamily
{
	/// <summary>
	/// Gets the family of a member, or <see langword="null"/> when a member of it is declared outside the solution.
	/// </summary>
	public static async Task<IReadOnlyList<ISymbol>?> FindAsync(ISymbol symbol, Solution solution, CancellationToken cancellationToken)
	{
		HashSet<ISymbol> family = new(SymbolEqualityComparer.Default);
		Queue<ISymbol> open = new();
		open.Enqueue(symbol);

		while (open.TryDequeue(out ISymbol? current))
		{
			ISymbol member = current.OriginalDefinition;
			if (!family.Add(member))
			{
				continue;
			}

			if (!member.Locations.Any(static location => location.IsInSource))
			{
				return null;
			}

			foreach (ISymbol related in Upwards(member))
			{
				open.Enqueue(related);
			}

			if (member.ContainingType?.TypeKind == TypeKind.Interface)
			{
				foreach (ISymbol implementation in await SymbolFinder.FindImplementationsAsync(member, solution, cancellationToken: cancellationToken).ConfigureAwait(false))
				{
					open.Enqueue(implementation);
				}
			}

			if (member.IsVirtual || member.IsAbstract || member.IsOverride)
			{
				foreach (ISymbol overriding in await SymbolFinder.FindOverridesAsync(member, solution, cancellationToken: cancellationToken).ConfigureAwait(false))
				{
					open.Enqueue(overriding);
				}
			}
		}

		return [.. family];
	}

	private static IEnumerable<ISymbol> Upwards(ISymbol member)
	{
		ISymbol? overridden = member switch
		{
			IMethodSymbol method => method.OverriddenMethod,
			IPropertySymbol property => property.OverriddenProperty,
			IEventSymbol @event => @event.OverriddenEvent,
			_ => null,
		};
		if (overridden is not null)
		{
			yield return overridden;
		}

		if (member.ContainingType is not { } type || member is ITypeSymbol)
		{
			yield break;
		}

		foreach (ISymbol candidate in type.AllInterfaces.SelectMany(face => face.GetMembers(member.Name)))
		{
			if (SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(candidate), member))
			{
				yield return candidate;
			}
		}
	}
}
