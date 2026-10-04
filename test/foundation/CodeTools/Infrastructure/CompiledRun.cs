// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.Loader;

using Microsoft.CodeAnalysis.Emit;

namespace GoldBull.CodeTools;

/// <summary>
/// Compiles the output of a generator run into an assembly and calls a generated method, so a test can see what the code renders
/// and not only what it says.
/// </summary>
internal static class CompiledRun
{
	/// <summary>
	/// Calls a static logging method of a type in the compiled output with a <see cref="CapturingLogger"/> as its first argument.
	/// </summary>
	/// <param name="run">The run whose output compilation holds the type.</param>
	/// <param name="typeName">The metadata name of the type, for example <c>Log</c>.</param>
	/// <param name="methodName">The name of the static method.</param>
	/// <param name="arguments">The arguments after the logger.</param>
	/// <returns>The only entry the method logged.</returns>
	public static CapturedLog Invoke(GeneratorRun run, string typeName, string methodName, params object?[] arguments)
	{
		ArgumentNullException.ThrowIfNull(run);
		ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
		ArgumentException.ThrowIfNullOrWhiteSpace(methodName);
		ArgumentNullException.ThrowIfNull(arguments);

		using MemoryStream stream = new();
		EmitResult result = run.OutputCompilation.Emit(stream);

		if (!result.Success)
		{
			throw new InvalidOperationException("The output does not compile: " + string.Join("; ", result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
		}

		stream.Position = 0;

		AssemblyLoadContext context = new("CompiledRun", isCollectible: true);

		try
		{
			Assembly assembly = context.LoadFromStream(stream);
			Type type = assembly.GetType(typeName, throwOnError: true)!;
			MethodInfo method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
				?? throw new InvalidOperationException($"{typeName} has no static method {methodName}.");
			CapturingLogger logger = new();

			_ = method.Invoke(null, [logger, .. arguments]);

			return logger.OnlyEntry;
		}
		finally
		{
			context.Unload();
		}
	}
}
