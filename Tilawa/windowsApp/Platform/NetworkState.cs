using System;
using Windows.Networking.Connectivity;

namespace TilawaWindows.Platform;

/// <summary>Whether Windows has a connection, and whether it is metered, read once per change.</summary>
internal static class NetworkState
{
    private static volatile bool _offline;
    private static volatile bool _metered;

    public static (bool Offline, bool Metered) Current => (_offline, _metered);

    /// <summary>Reads the network now and after every change, then calls <paramref name="changed"/> from a background thread.</summary>
    public static void Watch(Action changed)
    {
        Read();
        try
        {
            NetworkInformation.NetworkStatusChanged += _ =>
            {
                Read();
                changed();
            };
        }
        catch (Exception) { }
    }

    private static void Read()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            // Local access may still reach the provider; only no connection at all waits.
            _offline = profile == null || profile.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.None;
            var cost = profile?.GetConnectionCost();
            _metered = cost != null && (cost.NetworkCostType is NetworkCostType.Fixed or NetworkCostType.Variable || cost.Roaming || cost.OverDataLimit);
        }
        catch (Exception)
        {
            // Without an answer, a transfer is tried and fails on its own terms.
            _offline = false;
            _metered = false;
        }
    }
}
