// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Collections.Generic;

	/// <summary>
	/// Converts or maps Testcontainers dictionary configurations to official Docker configurations.
	/// </summary>
	/// <typeparam name="TTarget">Official Docker configuration type.</typeparam>
	internal abstract class DictionaryConverter<TTarget> : BaseConverter<IEnumerable<KeyValuePair<string, string>>, TTarget>
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="DictionaryConverter{TTarget}" /> class.
		/// </summary>
		/// <param name="name">Name of the converter.</param>
		protected DictionaryConverter(string name)
			: base(name)
		{
		}
	}
}
