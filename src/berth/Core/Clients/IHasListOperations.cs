// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Collections.Generic;
	using System.Threading;
	using System.Threading.Tasks;

	internal interface IHasListOperations<TListEntity, TInspectEntity>
	{
		Task<IEnumerable<TListEntity>> GetAllAsync(CancellationToken ct = default);

		Task<IEnumerable<TListEntity>> GetAllAsync(FilterByProperty filters, CancellationToken ct = default);

		Task<TInspectEntity> ByIdAsync(string id, CancellationToken ct = default);

		Task<bool> ExistsWithIdAsync(string id, CancellationToken ct = default);
	}
}
