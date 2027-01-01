// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>A registered store of a tenant of its own, and the users the tests act as.</summary>
internal sealed class StoreHost : IDisposable
{
	public const string ISSUER = "https://id.example";

	private readonly ServiceProvider _services;

	public StoreHost(NpgsqlDataSource dataSource, string? tenant = null, int keptRevisions = 3)
	{
		_services = new ServiceCollection()
			.AddSingleton(dataSource)
			.AddPostgreSqlDashboardStore(options =>
			{
				options.Tenant = tenant ?? Sql.NewTenant();
				options.KeptRevisions = keptRevisions;
			})
			.BuildServiceProvider();
		Store = _services.GetRequiredService<IDashboardStore>();
	}

	public IDashboardStore Store { get; }

	public static DashboardPrincipal Ann { get; } = new(ISSUER, "ann");

	public static DashboardPrincipal Bob { get; } = new(ISSUER, "bob", ["ops"]);

	public static DashboardPrincipal Administrator { get; } = new(ISSUER, "root", isAdministrator: true);

	public static DashboardContent Content(string name = "Board", string definition = """{"widgets":[]}""") => new(name, "About it", definition, 1);

	public async Task<Guid> CreateAsync(DashboardPrincipal? principal = null, string name = "Board")
		=> (await Store.CreateAsync(principal ?? Ann, Content(name), TestContext.Current.CancellationToken).ConfigureAwait(false)).Value!.Summary.Id;

	public void Dispose() => _services.Dispose();
}
