using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.IO;

namespace DisplayProbe;
static class Discovery {
    static bool Private(byte[] ip)=>ip.Length==4 && (ip[0]==10 || ip[0]==192 && ip[1]==168 || ip[0]==172 && ip[1]>=16 && ip[1]<=31);
    static async Task<IPAddress?> Probe(UnicastIPAddressInformation nic,byte[] key,CancellationToken ct){
        try{
            var local=nic.Address.GetAddressBytes();
            var mask=nic.IPv4Mask.GetAddressBytes();
            var broadcast=new IPAddress(local.Zip(mask,(a,m)=>(byte)(a|~m)).ToArray());
            using var udp=new UdpClient(new IPEndPoint(nic.Address,0)){EnableBroadcast=true};
            byte[] nonce=RandomNumberGenerator.GetBytes(32);
            byte[] query=[..nonce,..HMACSHA256.HashData(key,(byte[])[3,..nonce])];
            var response=udp.ReceiveAsync(ct).AsTask();
            while(!ct.IsCancellationRequested){
                await udp.SendAsync(query,new IPEndPoint(broadcast,38887),ct);
                if(await Task.WhenAny(response,Task.Delay(500,ct))!=response)continue;
                var packet=await response;
                var ip=packet.RemoteEndPoint.Address.GetAddressBytes();
                if(Private(ip) && packet.RemoteEndPoint.Port==38887 &&
                   CryptographicOperations.FixedTimeEquals(packet.Buffer,HMACSHA256.HashData(key,(byte[])[4,..nonce,..ip])))
                    return packet.RemoteEndPoint.Address;
                response=udp.ReceiveAsync(ct).AsTask();
            }
        }catch(Exception ex) when(ex is OperationCanceledException or SocketException){}
        return null;
    }
    public static async Task<IPAddress> Find(byte[] key,CancellationToken ct){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(12000);
        var tasks=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up &&
            n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
            .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
            .Where(a=>Private(a.Address.GetAddressBytes()) && a.PrefixLength<31)
            .Select(a=>Probe(a,key,timeout.Token)).ToList();
        while(tasks.Count>0){
            var task=await Task.WhenAny(tasks);
            tasks.Remove(task);
            if(await task is IPAddress ip){timeout.Cancel();return ip;}
        }
        throw new IOException("未发现已配对平板，请手动填写地址");
    }
}
