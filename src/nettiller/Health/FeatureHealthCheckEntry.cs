// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// One health check that a package contributed with <see cref="FeatureHealthCheckBuilderExtensions.AddFeatureHealthCheck{T}"/>: what is needed to make its registration for the health check service.
/// </summary>
/// <param name="Name">The name the check was added under; it passed the name grammar of the feature model.</param>
/// <param name="Owner">The package that added the check: a constant, the full name of its assembly.</param>
/// <param name="Resolve">Finds the check in a container, or returns <see langword="null"/> when the container does not hold it.</param>
/// <param name="FailureStatus">The status that an unhealthy result is reported as, or <see langword="null"/> for <see cref="HealthStatus.Unhealthy"/>.</param>
/// <param name="Tags">The tags of the registration.</param>
internal sealed record FeatureHealthCheckEntry(string Name, string Owner, Func<IServiceProvider, IHealthCheck?> Resolve, HealthStatus? FailureStatus, IReadOnlyList<string> Tags);
