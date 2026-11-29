using System.Net;
using System.Net.Sockets;

namespace ACCloud.DocumentStudio.Infrastructure.Webhooks;

/// <summary>
/// Handler HTTP que se niega a conectarse a direcciones internas (loopback,
/// redes privadas, link-local, metadatos de la nube). La revisión se hace sobre
/// la IP a la que realmente se conecta, así que un DNS que cambia de respuesta
/// entre la validación y la conexión (DNS rebinding) no la evade.
/// </summary>
public static class SafeNetworkHandler
{
    /// <param name="allowRedirects">
    /// Seguir redirecciones (hasta 3). Es seguro porque cada conexión, también la
    /// del destino de la redirección, pasa por la misma revisión de IP.
    /// </param>
    public static SocketsHttpHandler Create(bool allowPrivateNetworks, bool allowRedirects = false)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = allowRedirects,
            MaxAutomaticRedirections = 3,
            UseProxy = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = async (context, cancellationToken) =>
            {
                var host = context.DnsEndPoint.Host;
                var addresses = IPAddress.TryParse(host, out var literal)
                    ? [literal]
                    : await Dns.GetHostAddressesAsync(host, cancellationToken);

                var allowed = addresses
                    .Where(address => allowPrivateNetworks || IsPublic(address))
                    .ToArray();

                if (allowed.Length == 0)
                {
                    throw new HttpRequestException(
                        $"El destino '{host}' no está permitido: resuelve a una dirección interna o no resuelve.");
                }

                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

                try
                {
                    await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancellationToken);

                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
    }

    /// <summary>true si la dirección es enrutable en internet.</summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.Broadcast))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();

            return !(b[0] == 0                                  // 0.0.0.0/8
                     || b[0] == 10                              // 10.0.0.0/8
                     || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) // 100.64.0.0/10 (CGNAT)
                     || b[0] == 127                             // loopback
                     || (b[0] == 169 && b[1] == 254)            // link-local y metadatos de la nube
                     || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) // 172.16.0.0/12
                     || (b[0] == 192 && b[1] == 0 && b[2] == 0)   // 192.0.0.0/24
                     || (b[0] == 192 && b[1] == 168)            // 192.168.0.0/16
                     || (b[0] == 198 && (b[1] == 18 || b[1] == 19)) // 198.18.0.0/15
                     || b[0] >= 224);                           // multicast y reservadas
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();

            return !(address.IsIPv6LinkLocal
                     || address.IsIPv6SiteLocal
                     || address.IsIPv6Multicast
                     || (b[0] & 0xFE) == 0xFC);                 // fc00::/7 (ULA)
        }

        return false;
    }
}
