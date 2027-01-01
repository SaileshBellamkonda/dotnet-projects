// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// One use of a member: a call, a method group, a property read or write, or a construction.
/// </summary>
/// <param name="Operation">The operation that uses the member.</param>
/// <param name="Member">The method, property or constructor.</param>
internal readonly record struct MemberUse(IOperation Operation, ISymbol Member)
{
	/// <summary>
	/// Gets the type that declares the member.
	/// </summary>
	/// <value>The containing type.</value>
	public INamedTypeSymbol Type => Member.ContainingType;

	/// <summary>
	/// Gets the name of the member.
	/// </summary>
	/// <value>The name; <c>.ctor</c> for a construction.</value>
	public string Name => Member.Name;

	/// <summary>
	/// Gets a value indicating whether the member is a method or a constructor.
	/// </summary>
	/// <value><see langword="true"/> for a method or a constructor.</value>
	public bool IsMethod => Member is IMethodSymbol;

	/// <summary>
	/// Gets the number of parameters of a method.
	/// </summary>
	/// <value>The number of parameters, or 0 for a property.</value>
	public int ParameterCount => Member is IMethodSymbol method ? method.Parameters.Length : 0;

	/// <summary>
	/// Gets the name a message calls the use by.
	/// </summary>
	/// <value>The type and member name, or <c>new</c> and the type name for a construction.</value>
	public string Subject => Name == WellKnownMemberNames.InstanceConstructorName ? "new " + Type.Name : Type.Name + "." + Name;

	/// <summary>
	/// Gets the type the member is used on: the type of the receiver, also the first argument of an extension method, or
	/// the declaring type when there is no receiver.
	/// </summary>
	/// <value>The receiver type.</value>
	public ITypeSymbol Target
	{
		get
		{
			IOperation? receiver = Operation switch
			{
				IInvocationOperation { Instance: { } instance } => instance,
				IInvocationOperation { TargetMethod.IsExtensionMethod: true, Arguments.Length: > 0 } invocation => invocation.Arguments[0].Value,
				IMethodReferenceOperation reference => reference.Instance,
				IPropertyReferenceOperation reference => reference.Instance,
				_ => null,
			};

			// An argument or an inherited call can sit behind a conversion to a base type or an interface.
			while (receiver is IConversionOperation { IsImplicit: true } conversion)
			{
				receiver = conversion.Operand;
			}

			return receiver?.Type ?? Type;
		}
	}

	/// <summary>
	/// Gets the type a method or constructor is called on, for the rules that judge a client by what is done with it.
	/// </summary>
	/// <value><see cref="Target"/>, or <see langword="null"/> for a property and for a member that <see cref="object"/> declares.</value>
	public ITypeSymbol? CalledOn => IsMethod && Type.SpecialType != SpecialType.System_Object ? Target : null;

	/// <summary>
	/// Reads the member an operation uses.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <returns>The use, or <see langword="null"/> when the operation uses no member.</returns>
	public static MemberUse? From(IOperation operation)
	{
		ISymbol? member = operation switch
		{
			IInvocationOperation invocation => invocation.TargetMethod,
			IMethodReferenceOperation reference => reference.Method,
			IPropertyReferenceOperation reference => reference.Property,
			IObjectCreationOperation creation => creation.Constructor,
			_ => null,
		};

		return member?.ContainingType is null ? null : new MemberUse(operation, member);
	}

	/// <summary>
	/// Says whether the member is declared by a type.
	/// </summary>
	/// <param name="namespaceName">The namespace of the type.</param>
	/// <param name="typeName">The name of the type.</param>
	/// <returns><see langword="true"/> when the declaring type is that type.</returns>
	public bool IsOn(string namespaceName, string typeName) => TypeNames.Is(Type, namespaceName, typeName);

	/// <summary>
	/// Says whether the member is declared by a type or by one derived from it.
	/// </summary>
	/// <param name="namespaceName">The namespace of the base type.</param>
	/// <param name="typeName">The name of the base type.</param>
	/// <returns><see langword="true"/> when the declaring type is that type or derives from it.</returns>
	public bool IsOnDerived(string namespaceName, string typeName) => TypeNames.DerivesFrom(Type, namespaceName, typeName);
}
