// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Sample.HttpClientDemo;

/// <summary>
/// The typed client of the catalog. It sends and receives Lode.
/// </summary>
/// <param name="http">The client that the factory made.</param>
/// <param name="context">The Lode metadata of the exchanged values.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The typed client factory creates it.")]
internal sealed class CatalogClient(HttpClient http, ProductContext context)
{
	/// <summary>Gets one product.</summary>
	/// <param name="id">The identifier of the product.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the product.</returns>
	/// <exception cref="LodeHttpException">Thrown when the server does not answer with a product.</exception>
	public Task<Product> GetAsync(int id, CancellationToken cancellationToken = default)
		=> http.GetFromLodeAsync<Product>(string.Create(CultureInfo.InvariantCulture, $"products/{id}"), context, cancellationToken);

	/// <summary>Adds a product and returns what the server stored.</summary>
	/// <param name="product">The product to add.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the stored product.</returns>
	/// <exception cref="LodeHttpException">Thrown when the server refuses the product.</exception>
	public async Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default)
	{
		using HttpResponseMessage response = await http.PostAsLodeAsync("products", product, context, cancellationToken).ConfigureAwait(false);
		return await response.ReadFromLodeAsync<Product>(context, cancellationToken).ConfigureAwait(false);
	}
}
