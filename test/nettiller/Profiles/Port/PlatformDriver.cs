// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// A driver that is nothing but a descriptor: every behaviour is the base one, so a registry can serve a platform of the test's own making.
/// </summary>
/// <param name="descriptor">The description of the platform.</param>
internal sealed class PlatformDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor);
