// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Reflection.Emit;

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// An exception of a type that a library this repository does not reference would declare, made at run time: the log sanitizers recognize a transport by the namespace of the exception type, and an
/// application may register a transport of its own.
/// </summary>
public static class ForeignTransportFailure
{
	private static readonly Lock _gate = new();

	private static readonly Dictionary<string, Type> _types = [];

	/// <summary>Creates an exception whose type has the given full name.</summary>
	/// <param name="typeName">The full name of the type, with its namespace.</param>
	/// <param name="message">The message of the exception.</param>
	/// <returns>The exception.</returns>
	public static Exception Create(string typeName, string message)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(typeName);

		Type? type;
		lock (_gate)
		{
			if (!_types.TryGetValue(typeName, out type))
			{
				type = Define(typeName);
				_types.Add(typeName, type);
			}
		}

		return (Exception)Activator.CreateInstance(type, message)!;
	}

	private static Type Define(string typeName)
	{
		ModuleBuilder module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Foreign." + typeName), AssemblyBuilderAccess.Run).DefineDynamicModule("Foreign");
		TypeBuilder type = module.DefineType(typeName, TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, typeof(Exception));
		ILGenerator body = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [typeof(string)]).GetILGenerator();
		body.Emit(OpCodes.Ldarg_0);
		body.Emit(OpCodes.Ldarg_1);
		body.Emit(OpCodes.Call, typeof(Exception).GetConstructor([typeof(string)])!);
		body.Emit(OpCodes.Ret);
		return type.CreateType();
	}
}
