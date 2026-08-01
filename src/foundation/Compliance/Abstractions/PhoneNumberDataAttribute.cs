// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Classifies a parameter, property or field as a phone number.
/// </summary>
/// <remarks>
/// The attribute carries <see cref="Taxonomy.PhoneNumber"/>; the redactor registered for that classification masks the value
/// before it is logged. The suffix <c>Data</c> keeps the name clear of the attributes in <c>System.ComponentModel.DataAnnotations</c>.
/// </remarks>
/// <seealso cref="Taxonomy"/>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
public sealed class PhoneNumberDataAttribute : DataClassificationAttribute
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PhoneNumberDataAttribute"/> class.
	/// </summary>
	public PhoneNumberDataAttribute()
		: base(Taxonomy.PhoneNumber)
	{
	}
}
