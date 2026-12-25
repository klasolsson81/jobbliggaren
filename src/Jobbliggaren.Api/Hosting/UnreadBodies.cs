using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;

namespace Jobbliggaren.Api.Hosting;

/// <summary>
/// #2554: what one connection may hold of a body that nobody has read yet. Such a request costs only its buffers,
/// and the kernel's count against the container's memory as Kestrel's do. By default they grow until they hold a
/// whole upload, so a line of waiting uploads would be as heavy as the uploads themselves. The caller is the web
/// container on the same machine, where a small buffer costs no speed.
/// </summary>
internal static class UnreadBodies
{
    internal const int BytesPerConnection = 256 * 1024;

    internal static IWebHostBuilder HoldLittleOfAnUnreadBody(this IWebHostBuilder host) => host
        .ConfigureKestrel(options => options.Limits.MaxRequestBufferSize = BytesPerConnection)
        .UseSockets(options => options.CreateBoundListenSocket = endpoint =>
        {
            // The connections inherit the size, which also turns off the kernel's own growth of it.
            var socket = SocketTransportOptions.CreateDefaultBoundListenSocket(endpoint);
            socket.ReceiveBufferSize = BytesPerConnection;
            return socket;
        });
}
