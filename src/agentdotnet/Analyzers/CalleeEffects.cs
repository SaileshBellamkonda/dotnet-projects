// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// The effects a use of a member has because of what is said about that member: its declaration, read from source or from
/// a referenced assembly, and the consumer's catalogue. A member that neither covers adds none.
/// </summary>
internal static class CalleeEffects
{
	/// <summary>
	/// Finds the effects of the member an operation calls, names as a method group, reads, writes or constructs. The member
	/// is the one the compiler binds, so the implementations and overrides behind a virtual or interface call are not
	/// consulted. Calls to delegates, lambdas and local functions are not followed.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="catalog">The consumer's catalogue.</param>
	/// <returns>The effects and the name a message calls the use by, or <see langword="null"/> when nothing says the member has an effect.</returns>
	public static (DeclaredEffects Effects, string Subject)? Match(IOperation operation, ConsumerCatalog catalog)
	{
		if (MemberUse.From(operation) is not { } use
			|| use.Member is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction or MethodKind.DelegateInvoke })
		{
			return null;
		}

		ISymbol member = use.Member is IMethodSymbol { ReducedFrom: { } extension } ? extension : use.Member;
		DeclaredEffects effects = catalog.Find(member) | Declared(operation, member);

		return effects == DeclaredEffects.None ? null : (effects, use.Subject);
	}

	private static DeclaredEffects Declared(IOperation operation, ISymbol member)
	{
		if (member is not IPropertySymbol property)
		{
			return DeclaredOn(member);
		}

		// An accessor can declare for itself, so only the accessors the use runs count.
		DeclaredEffects effects = DeclaredEffects.None;
		(bool reads, bool writes) = AccessOf(operation);

		if (reads)
		{
			effects |= DeclaredOn((ISymbol?)property.GetMethod ?? property);
		}

		if (writes)
		{
			effects |= DeclaredOn((ISymbol?)property.SetMethod ?? property);
		}

		return effects;
	}

	private static DeclaredEffects DeclaredOn(ISymbol member) => EffectDeclaration.Find(member)?.Effects ?? DeclaredEffects.None;

	private static (bool Reads, bool Writes) AccessOf(IOperation operation)
	{
		IOperation current = operation;

		// A target of a deconstruction sits inside one tuple or more.
		while (current.Parent is ITupleOperation tuple)
		{
			current = tuple;
		}

		return current.Parent switch
		{
			ISimpleAssignmentOperation assignment when assignment.Target == current => (false, true),
			IDeconstructionAssignmentOperation deconstruction when deconstruction.Target == current => (false, true),
			IAssignmentOperation assignment when assignment.Target == current => (true, true),
			IIncrementOrDecrementOperation => (true, true),
			_ => (true, false),
		};
	}
}
