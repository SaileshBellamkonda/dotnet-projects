// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools;

/// <summary>
/// Builds the C# source the generator tests feed to <see cref="GeneratorHarness"/>.
/// </summary>
internal static class LogSource
{
	/// <summary>
	/// The directives every test source starts with, so the sources can stay short.
	/// </summary>
	public const string USINGS = """
		using System;
		using System.Collections.Generic;
		using System.Globalization;
		using GoldBull.Logging;
		using Microsoft.Extensions.Compliance.Classification;
		using Microsoft.Extensions.Compliance.Redaction;
		using Microsoft.Extensions.Logging;

		""";

	/// <summary>
	/// Declarations of the classification attributes the tests apply to parameters: a plain one, one with a string and an enum
	/// argument, one with many primitive arguments, and three the generator refuses (named argument, type argument, array argument).
	/// </summary>
	public const string CLASSIFICATION_ATTRIBUTES = """
		public enum Sensitivity { Low = 1, High = 5 }

		[AttributeUsage(AttributeTargets.Parameter)]
		public sealed class SecretAttribute : DataClassificationAttribute
		{
			public SecretAttribute() : base(new DataClassification("Tests", "Secret")) { }
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		public sealed class LabelledAttribute : DataClassificationAttribute
		{
			public LabelledAttribute(string label, Sensitivity level) : base(new DataClassification("Tests", label + ":" + level)) { }
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		public sealed class NumbersAttribute : DataClassificationAttribute
		{
			public NumbersAttribute(int a, long b, bool c, char d, double e, string? f, byte g) : base(new DataClassification("Tests", "Numbers")) { }
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		public sealed class FloatingAttribute : DataClassificationAttribute
		{
			public FloatingAttribute(float single, double precise) : base(new DataClassification("Tests", "Floating")) { }
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		public sealed class NamedAttribute : DataClassificationAttribute
		{
			public NamedAttribute() : base(new DataClassification("Tests", "Named")) { }

			public int Extra { get; set; }
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		public sealed class TypedAttribute : DataClassificationAttribute
		{
			public TypedAttribute(Type type) : base(new DataClassification("Tests", "Typed")) { }
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		public sealed class ArrayAttribute : DataClassificationAttribute
		{
			public ArrayAttribute(int[] values) : base(new DataClassification("Tests", "Array")) { }
		}
		""";

	/// <summary>
	/// Puts the usual directives in front of a body of declarations.
	/// </summary>
	/// <param name="body">The declarations.</param>
	/// <returns>A complete compilation unit.</returns>
	public static string Wrap(string body)
	{
		ArgumentNullException.ThrowIfNull(body);

		return USINGS + "\n" + body + "\n";
	}

	/// <summary>
	/// Wraps members in a <c>public static partial class Log</c> in the global namespace.
	/// </summary>
	/// <param name="members">The members of the class, normally attributed partial methods.</param>
	/// <returns>A complete compilation unit.</returns>
	public static string StaticClass(string members)
	{
		ArgumentNullException.ThrowIfNull(members);

		return Wrap("public static partial class Log\n{\n" + members + "\n}");
	}

	/// <summary>
	/// Wraps members in a <c>public partial class Service</c> with an <c>ILogger</c> field, in the global namespace.
	/// </summary>
	/// <param name="members">The members of the class, normally attributed partial methods.</param>
	/// <returns>A complete compilation unit.</returns>
	public static string ServiceClass(string members)
	{
		ArgumentNullException.ThrowIfNull(members);

		return Wrap("public partial class Service\n{\n\tprivate readonly ILogger _logger;\n\n\tpublic Service(ILogger logger)\n\t{\n\t\t_logger = logger;\n\t}\n\n" + members + "\n}");
	}

	/// <summary>
	/// Puts the usual directives and the classification attributes in front of a body of declarations.
	/// </summary>
	/// <param name="body">The declarations.</param>
	/// <returns>A complete compilation unit.</returns>
	public static string WithClassification(string body)
	{
		ArgumentNullException.ThrowIfNull(body);

		return Wrap(CLASSIFICATION_ATTRIBUTES + "\n\n" + body);
	}
}
