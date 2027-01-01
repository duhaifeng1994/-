using System.Buffers.Binary;
using System.IO;

namespace DisplayProbe;

// FFmpeg FLV tags delimit complete AVC access units without reading the next frame.
static class AvcPackets {
    const int Max=8*1024*1024;
    static readonly byte[] Start={0,0,0,1};
    static void Require(bool valid){
        if(!valid)throw new InvalidDataException("无效的 AVC 数据包");
    }
    static int Length(ReadOnlySpan<byte> bytes,int count){
        Require(bytes.Length>=count && count is >=1 and <=4);
        int value=0;
        for(int i=0;i<count;i++)value=(value<<8)|bytes[i];
        return value;
    }
    static void CopyNal(ref ReadOnlySpan<byte> data,int count,MemoryStream output){
        var n=Length(data,count);
        data=data[count..];
        Require(n>0 && n<=data.Length && output.Length+4+n<=Max);
        output.Write(Start);
        output.Write(data[..n]);
        data=data[n..];
    }
    static int ReadConfig(ReadOnlySpan<byte> data,MemoryStream config){
        Require(data.Length>=7 && data[0]==1);
        var prefix=(data[4]&3)+1;
        data=data[5..];
        config.SetLength(0);
        for(int group=0;group<2;group++){
            Require(data.Length>0);
            int n=data[0] & (group==0?31:255);
            Require(n>0);
            data=data[1..];
            while(n-->0)CopyNal(ref data,2,config);
        }
        return prefix;
    }
    public static async Task Read(Stream stream,Func<ReadOnlyMemory<byte>,Task> send,Route? target,CancellationToken token){
        var header=new byte[13];
        await stream.ReadExactlyAsync(header,token);
        Require(header.AsSpan(0,3).SequenceEqual("FLV"u8) && Length(header.AsSpan(5),4)==9);
        byte[] buf=new byte[256*1024];
        using var config=new MemoryStream();
        using var frame=new MemoryStream();
        int prefix=0;
        while(true){
            if(await stream.ReadAsync(header.AsMemory(0,1),token)==0)return;
            await stream.ReadExactlyAsync(header.AsMemory(1,10),token);
            int size=Length(header.AsSpan(1),3);
            Require(size<=Max);
            if(buf.Length<size+4)buf=new byte[size+4];
            await stream.ReadExactlyAsync(buf.AsMemory(0,size+4),token);
            Require(BinaryPrimitives.ReadInt32BigEndian(buf.AsSpan(size))==size+11);
            if(header[0]!=9)continue;
            Require(size>=5 && (buf[0]&15)==7);
            if(buf[1]==2)return;
            if(buf[1]==0){prefix=ReadConfig(buf.AsSpan(5,size-5),config);continue;}
            Require(buf[1]==1 && prefix>0);
            // The consumer completes its TLS write before the next packet reuses buf.
            ReadOnlyMemory<byte> packet;
            Require(size>5);
            if(prefix==4 && buf[0]>>4!=1){
                int pos=5;
                while(pos<size){
                    var length=Length(buf.AsSpan(pos,size-pos),4);
                    Require(length>0 && length<=size-pos-4);
                    BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(pos,4),1);
                    pos+=4+length;
                }
                packet=buf.AsMemory(5,size-5);
            }else{
                frame.SetLength(0);
                if(buf[0]>>4==1)config.WriteTo(frame);
                ReadOnlySpan<byte> data=buf.AsSpan(5,size-5);
                while(!data.IsEmpty)CopyNal(ref data,prefix,frame);
                packet=frame.GetBuffer().AsMemory(0,(int)frame.Length);
            }
            if(target!=null)LayoutCheck.Position(target,Displays.ActiveRoutes(false,queryOnly:true));
            await send(packet);
        }
    }
}
