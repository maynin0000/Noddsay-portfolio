using System;
using System.IO;
using System.Text;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Self-contained GIF89a export: full frames, 256-colour palette, infinite replay, no executable dependency.</summary>
    public static class AnimatedGifWriter
    {
        public static void Write(string path,SmileClip clip)
        {
            if(clip==null||clip.Frames.Length<2)throw new ArgumentException("An animated clip needs at least two frames.");
            using var stream=File.Create(path);
            using var writer=new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("GIF89a"));
            writer.Write((ushort)clip.Width);writer.Write((ushort)clip.Height);
            writer.Write((byte)0xF7);writer.Write((byte)0);writer.Write((byte)0);
            for(int i=0;i<256;i++){writer.Write((byte)(((i>>5)&7)*255/7));writer.Write((byte)(((i>>2)&7)*255/7));writer.Write((byte)((i&3)*255/3));}
            writer.Write(new byte[]{0x21,0xFF,11});writer.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));writer.Write(new byte[]{3,1,0,0,0});
            int frameIndex=0;
            foreach(var frame in clip.Frames)
            {
                int delay=(int)Math.Round((frameIndex+1)*100.0/clip.FramesPerSecond)-(int)Math.Round(frameIndex*100.0/clip.FramesPerSecond);frameIndex++;
                writer.Write(new byte[]{0x21,0xF9,4,4});writer.Write((ushort)Math.Max(2,delay));writer.Write((ushort)0);
                writer.Write((byte)0x2C);writer.Write((ushort)0);writer.Write((ushort)0);writer.Write((ushort)clip.Width);writer.Write((ushort)clip.Height);writer.Write((byte)0);
                writer.Write((byte)8);
                using var codes=new MemoryStream();int bits=0,bitCount=0;
                void Code(int value){bits|=value<<bitCount;bitCount+=9;while(bitCount>=8){codes.WriteByte((byte)bits);bits>>=8;bitCount-=8;}}
                Code(256);int run=0;
                // Reset before the decoder dictionary grows beyond 9 bits. Predictable memory and bounded encoding cost.
                for(int y=clip.Height-1;y>=0;y--)for(int x=0;x<clip.Width;x++)
                {
                    if(run==200){Code(256);run=0;}
                    var c=frame[y*clip.Width+x];Code((c.r&0xE0)|((c.g>>3)&0x1C)|(c.b>>6));run++;
                }
                Code(257);if(bitCount>0)codes.WriteByte((byte)bits);
                var data=codes.ToArray();
                for(int at=0;at<data.Length;at+=255){int count=Math.Min(255,data.Length-at);writer.Write((byte)count);writer.Write(data,at,count);}
                writer.Write((byte)0);
            }
            writer.Write((byte)0x3B);
        }
    }
}
