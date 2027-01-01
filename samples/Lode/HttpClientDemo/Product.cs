// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Sample.HttpClientDemo;

/// <summary>
/// A product, the value that client and server exchange.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Price">The price.</param>
internal sealed record Product(int Id, string Name, decimal Price);

/// <summary>
/// The Lode metadata that client and server share, written by the source generator.
/// </summary>
[LodeSerializable(typeof(Product))]
internal sealed partial class ProductContext : LodeSerializerContext;
