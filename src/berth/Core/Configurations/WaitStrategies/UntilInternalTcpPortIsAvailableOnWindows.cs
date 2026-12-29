// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.WaitStrategies;

internal class UntilInternalTcpPortIsAvailableOnWindows(int containerPort) : UntilWindowsCommandIsCompleted($"Exit(-Not((Test-NetConnection -ComputerName 'localhost' -Port {containerPort}).TcpTestSucceeded))")
{
}
