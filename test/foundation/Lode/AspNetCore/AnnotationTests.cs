// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Tests that the parts that are not fit for trimming say so.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnnotationTests
{
	/// <summary>The MVC formatters carry no AOT claim: a program that uses them is warned.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-016")]
	[InlineData(typeof(LodeInputFormatter))]
	[InlineData(typeof(LodeOutputFormatter))]
	public void Formatters_ShouldDeclareThatTheyAreNotFitForAot(Type formatter)
	{
		Assert.NotNull(formatter);
		Assert.NotNull(formatter.GetCustomAttribute<RequiresUnreferencedCodeAttribute>());
		Assert.NotNull(formatter.GetCustomAttribute<RequiresDynamicCodeAttribute>());
	}
}
