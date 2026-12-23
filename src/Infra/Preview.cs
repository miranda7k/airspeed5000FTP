using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AirSpeed {
 // Audio output used as the master clock of the preview.
 interface IAudioSink:IDisposable {
  void Write(byte[] data,int count,Func<bool> stop);
  double Played {get;}   // seconds actually heard since Reset
  double Queued {get;}   // seconds handed to the device since Reset
  void Pause();
  void Resume();
  void Reset();
 }

 // PCM 16-bit stereo 48 kHz through winmm.dll, which ships with every Windows version.
 sealed class WaveOutSink:IAudioSink {
  [StructLayout(LayoutKind.Sequential)]struct WaveFormat {public short Tag,Channels;public int Rate,Bytes;public short Align,Bits,Extra;}
  [StructLayout(LayoutKind.Sequential)]struct Header {public IntPtr Data;public int Length,Recorded;public IntPtr User;public int Flags,Loops;public IntPtr Next,Reserved;}
  [StructLayout(LayoutKind.Sequential)]struct MmTime {public int Type,Value,Pad;}
  [DllImport("winmm.dll")]static extern int waveOutOpen(out IntPtr handle,int device,ref WaveFormat format,IntPtr callback,IntPtr instance,int flags);
  [DllImport("winmm.dll")]static extern int waveOutPrepareHeader(IntPtr handle,IntPtr header,int size);
  [DllImport("winmm.dll")]static extern int waveOutUnprepareHeader(IntPtr handle,IntPtr header,int size);
  [DllImport("winmm.dll")]static extern int waveOutWrite(IntPtr handle,IntPtr header,int size);
  [DllImport("winmm.dll")]static extern int waveOutReset(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveOutPause(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveOutRestart(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveOutClose(IntPtr handle);
  [DllImport("winmm.dll")]static extern int waveOutGetPosition(IntPtr handle,ref MmTime time,int size);
  const int Buffers=8,BufferBytes=9600,Done=1,Prepared=2;
  static readonly int FlagsOffset=Marshal.OffsetOf(typeof(Header),"Flags").ToInt32();
  static readonly int HeaderSize=Marshal.SizeOf(typeof(Header));
  readonly IntPtr device;
  readonly IntPtr[] headers=new IntPtr[Buffers],data=new IntPtr[Buffers];
  readonly object gate=new object();
  long queuedBytes,baseSamples;
  public WaveOutSink(){
   WaveFormat format=new WaveFormat{Tag=1,Channels=2,Rate=48000,Bits=16,Align=4,Bytes=48000*4};
   if(waveOutOpen(out device,-1,ref format,IntPtr.Zero,IntPtr.Zero,0)!=0)throw new IOException("Sem saída de áudio disponível.");
   for(int i=0;i<Buffers;i++){
    data[i]=Marshal.AllocHGlobal(BufferBytes);headers[i]=Marshal.AllocHGlobal(HeaderSize);
    Marshal.StructureToPtr(new Header{Data=data[i],Length=BufferBytes,Flags=Done},headers[i],false);
   }
  }
  int Flags(int i){return Marshal.ReadInt32(headers[i],FlagsOffset);}
  // Some drivers answer in bytes (TIME_BYTES) instead of the requested samples.
  long Samples(){MmTime time=new MmTime{Type=2};waveOutGetPosition(device,ref time,12);return time.Type==4?(uint)time.Value/4L:(uint)time.Value;}
  public void Write(byte[] buffer,int count,Func<bool> stop){
   int offset=0;
   while(offset<count){
    int free=-1;
    while(free<0){
     if(stop())return;
     lock(gate)for(int i=0;i<Buffers;i++)if((Flags(i)&Done)!=0){free=i;break;}
     if(free<0)Thread.Sleep(4);
    }
    int n=Math.Min(BufferBytes,count-offset);
    lock(gate){
     if((Flags(free)&Prepared)!=0)waveOutUnprepareHeader(device,headers[free],HeaderSize);
     Marshal.Copy(buffer,offset,data[free],n);
     Marshal.StructureToPtr(new Header{Data=data[free],Length=n},headers[free],false);
     waveOutPrepareHeader(device,headers[free],HeaderSize);
     waveOutWrite(device,headers[free],HeaderSize);
     queuedBytes+=n;
    }
    offset+=n;
   }
  }
  public double Played {get{
   lock(gate){return (Samples()-baseSamples)/48000.0;}
  }}
  public double Queued {get{lock(gate)return queuedBytes/192000.0;}}
  public void Pause(){lock(gate)waveOutPause(device);}
  public void Resume(){lock(gate)waveOutRestart(device);}
  public void Reset(){
   lock(gate){
    waveOutReset(device);
    for(int i=0;i<Buffers;i++)if((Flags(i)&Prepared)!=0)waveOutUnprepareHeader(device,headers[i],HeaderSize);
    baseSamples=Samples();queuedBytes=0;
    waveOutRestart(device);
   }
  }
  public void Dispose(){
   lock(gate){
    waveOutReset(device);
    for(int i=0;i<Buffers;i++){if((Flags(i)&Prepared)!=0)waveOutUnprepareHeader(device,headers[i],HeaderSize);Marshal.FreeHGlobal(headers[i]);Marshal.FreeHGlobal(data[i]);}
    waveOutClose(device);
   }
  }
 }

 // No sound device (or not Windows): a wall clock that consumes audio in real time.
 sealed class SilentSink:IAudioSink {
  readonly Stopwatch clock=new Stopwatch();
  long queuedBytes;
  public void Write(byte[] buffer,int count,Func<bool> stop){
   lock(this){queuedBytes+=count;if(!clock.IsRunning&&clock.ElapsedTicks==0)clock.Start();}
   while(Queued-Played>0.4&&!stop())Thread.Sleep(10);
  }
  public double Played {get{lock(this)return Math.Min(clock.Elapsed.TotalSeconds,queuedBytes/192000.0);}}
  public double Queued {get{lock(this)return queuedBytes/192000.0;}}
  public void Pause(){lock(this)clock.Stop();}
  public void Resume(){lock(this)if(queuedBytes>0)clock.Start();}
  public void Reset(){lock(this){clock.Reset();queuedBytes=0;}}
  public void Dispose(){}
 }

 // Runs ffmpeg with its output on a pipe and hands the stream to `read`.
 static class Pipes {
  public static void Read(string tool,string args,Func<bool> stop,Action<Stream> read){Read(tool,args,stop,read,null);}
  // `running` lets the owner kill a process that is still starting up (seeking a 4K file can take a second).
  public static void Read(string tool,string args,Func<bool> stop,Action<Stream> read,List<Process> running){
   using(Process process=new Process()){
    process.StartInfo=new ProcessStartInfo(tool,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
    process.ErrorDataReceived+=delegate{};
    process.Start();
    if(running!=null)lock(running)running.Add(process);
    try{process.BeginErrorReadLine();if(!stop())read(process.StandardOutput.BaseStream);}
    catch(IOException){if(!stop())throw;}
    finally{
     if(running!=null)lock(running)running.Remove(process);
     Kill(process);
    }
   }
  }
  public static void Kill(Process process){
   try{if(!process.HasExited){process.Kill();process.WaitForExit(2000);}}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  }
  public static int Fill(Stream stream,byte[] buffer,int count){
   int total=0;
   while(total<count){int n=stream.Read(buffer,total,count-total);if(n<=0)break;total+=n;}
   return total;
  }
 }

 public class PreviewFrame {
  public long Index;     // frame number in the program, 29.97 per second
  public byte[] Pixels;  // BGR24, Width × Height
 }

 // Plays the assembled program (trims, order, backdrop and E/D channels) as it will go on air.
 // Video and audio come from two ffmpeg pipes per clip; the audio device is the clock.
 public sealed class PreviewPlayer:IDisposable {
  public const int Width=640,Height=360,FrameBytes=Width*Height*3;
  readonly string ffmpeg;
  readonly IAudioSink sink;
  readonly bool silentDevice;
  readonly Queue<PreviewFrame> frames=new Queue<PreviewFrame>();
  readonly Stack<byte[]> pool=new Stack<byte[]>();
  readonly Queue<double[]> levels=new Queue<double[]>();
  readonly List<Process> running=new List<Process>();
  RenderJob job;List<Segment> plan;bool toneMap;
  Thread video,audio;volatile bool stopping,paused,audioDone;
  long startFrame;
  public string Error;
  public PreviewPlayer(string ffmpeg):this(ffmpeg,true){}
  // sound=false: frames only (scrubbing), without opening the audio device.
  public PreviewPlayer(string ffmpeg,bool sound){
   this.ffmpeg=ffmpeg;
   if(!sound){sink=new SilentSink();silentDevice=true;return;}
   try{sink=new WaveOutSink();}catch(DllNotFoundException){sink=new SilentSink();silentDevice=true;}
   catch(EntryPointNotFoundException){sink=new SilentSink();silentDevice=true;}
   catch(IOException){sink=new SilentSink();silentDevice=true;}
  }
  public bool HasSound {get{return !silentDevice;}}
  public bool Playing {get{return (video!=null||audio!=null)&&!paused&&!Ended;}}
  public bool Paused {get{return paused;}}
  public bool Ended {get{return audioDone&&sink.Played>=sink.Queued-0.01;}}
  public double Total {get{return plan==null||plan.Count==0?0:JoinPlanner.SecondsAt(plan[plan.Count-1].StartFrame+plan[plan.Count-1].Frames);}}
  // Program time heard right now.
  public double Position {get{return JoinPlanner.SecondsAt(startFrame)+sink.Played;}}
  public void Load(RenderJob program,bool canToneMap){Stop();job=program;toneMap=canToneMap;plan=new JoinPlanner().Plan(program);}
  public void Play(double at){
   Stop();if(plan==null)return;
   long frame=Math.Max(0,Math.Min(JoinPlanner.FramesOf(at),JoinPlanner.FramesOf(Total)-1));
   startFrame=frame;stopping=false;paused=false;audioDone=false;Error=null;sink.Reset();
   int first=0;while(first<plan.Count-1&&plan[first].StartFrame+plan[first].Frames<=frame)first++;
   double offset=JoinPlanner.SecondsAt(frame-plan[first].StartFrame);
   video=new Thread(delegate(){Guard(delegate{Decode(first,offset);});}){IsBackground=true,Name="preview-video"};
   audio=new Thread(delegate(){Guard(delegate{Sound(first,offset);});audioDone=true;}){IsBackground=true,Name="preview-audio"};
   video.Start();audio.Start();
  }
  void Guard(Action work){try{work();}catch(Exception ex){if(!stopping)Error=ex.Message;}}
  bool Stopped(){return stopping;}
  void Decode(int first,double offset){
   for(int k=first;k<plan.Count&&!stopping;k++){
    long index=plan[k].StartFrame+(k==first?JoinPlanner.FramesOf(offset):0);
    long last=plan[k].StartFrame+plan[k].Frames;
    Pipes.Read(ffmpeg,JoinPlanner.PreviewVideo(job,k,k==first?offset:0,Width,Height,toneMap),Stopped,delegate(Stream stream){
     while(!stopping&&index<last){
      byte[] pixels;lock(frames)pixels=pool.Count>0?pool.Pop():new byte[FrameBytes];
      if(Pipes.Fill(stream,pixels,FrameBytes)<FrameBytes)break;
      // Keep at most ~0.4 s decoded: bounded memory, and the next clip starts while this one plays.
      while(!stopping){lock(frames)if(frames.Count<12)break;Thread.Sleep(5);}
      lock(frames)frames.Enqueue(new PreviewFrame{Index=index++,Pixels=pixels});
     }
    },running);
   }
  }
  void Sound(int first,double offset){
   byte[] chunk=new byte[9600];
   for(int k=first;k<plan.Count&&!stopping;k++){
    double at=JoinPlanner.SecondsAt(plan[k].StartFrame+(k==first?JoinPlanner.FramesOf(offset):0))-JoinPlanner.SecondsAt(startFrame);
    long expected=(long)Math.Round(JoinPlanner.SecondsAt(plan[k].Frames-(k==first?JoinPlanner.FramesOf(offset):0))*48000)*4,written=0;
    Pipes.Read(ffmpeg,JoinPlanner.PreviewAudio(job,k,k==first?offset:0),Stopped,delegate(Stream stream){
     while(!stopping&&written<expected){
      int n=Pipes.Fill(stream,chunk,(int)Math.Min(chunk.Length,expected-written));
      if(n<=0)break;
      Meter(chunk,n,at+written/192000.0);
      sink.Write(chunk,n,Stopped);written+=n;
     }
    },running);
    // Keep the clock aligned with video if a clip delivered less audio than planned.
    if(!stopping&&written<expected){
     Array.Clear(chunk,0,chunk.Length);
     while(!stopping&&written<expected){int n=(int)Math.Min(chunk.Length,expected-written);sink.Write(chunk,n,Stopped);written+=n;}
    }
   }
  }
  void Meter(byte[] pcm,int count,double at){
   int left=0,right=0;
   for(int i=0;i+3<count;i+=4){
    int l=Math.Abs((int)BitConverter.ToInt16(pcm,i)),r=Math.Abs((int)BitConverter.ToInt16(pcm,i+2));
    if(l>left)left=l;if(r>right)right=r;
   }
   lock(levels){levels.Enqueue(new double[]{at,left/32768.0,right/32768.0});while(levels.Count>200)levels.Dequeue();}
  }
  // Peak levels (0..1) of what is being heard now.
  public double[] Levels(){
   double now=sink.Played;double[] current=null;
   lock(levels){while(levels.Count>0&&levels.Peek()[0]<=now)current=levels.Dequeue();}
   return current==null?null:new double[]{current[1],current[2]};
  }
  // The frame that should be on screen now; older frames are dropped and recycled.
  public PreviewFrame Take(){
   long due=startFrame+(long)Math.Floor(sink.Played*30000/1001);
   PreviewFrame shown=null;
   lock(frames){
    while(frames.Count>0&&frames.Peek().Index<=due){
     if(shown!=null)pool.Push(shown.Pixels);
     shown=frames.Dequeue();
    }
   }
   return shown;
  }
  public void Recycle(PreviewFrame frame){if(frame!=null)lock(frames)if(pool.Count<16)pool.Push(frame.Pixels);}
  public void Pause(){if(video==null||paused)return;paused=true;sink.Pause();}
  public void Resume(){if(!paused)return;paused=false;sink.Resume();}
  public void Stop(){
   stopping=true;
   if(paused){sink.Resume();paused=false;}
   List<Process> live;lock(running)live=new List<Process>(running);
   foreach(Process process in live)Pipes.Kill(process);
   foreach(Thread t in new Thread[]{video,audio})if(t!=null&&!t.Join(3000))t.Interrupt();
   video=null;audio=null;
   lock(frames){while(frames.Count>0)pool.Push(frames.Dequeue().Pixels);}
   lock(levels)levels.Clear();
   sink.Reset();
  }
  // One composed frame at `at`, for scrubbing while stopped.
  public byte[] Still(double at){
   if(plan==null)return null;
   long frame=Math.Max(0,Math.Min(JoinPlanner.FramesOf(at),JoinPlanner.FramesOf(Total)-1));
   int k=0;while(k<plan.Count-1&&plan[k].StartFrame+plan[k].Frames<=frame)k++;
   byte[] pixels=new byte[FrameBytes];int read=0;
   Pipes.Read(ffmpeg,JoinPlanner.PreviewVideo(job,k,JoinPlanner.SecondsAt(frame-plan[k].StartFrame),Width,Height,toneMap),delegate{return false;},
    delegate(Stream stream){read=Pipes.Fill(stream,pixels,FrameBytes);});
   return read==FrameBytes?pixels:null;
  }
  public void Dispose(){Stop();sink.Dispose();}
 }

 // Filmstrip and waveform for the timeline, decoded once per clip.
 public static class MediaSketch {
  public const int ThumbWidth=112,ThumbHeight=63;
  public static List<byte[]> Thumbs(string ffmpeg,SourceMedia m,int count,Func<bool> stop){
   List<byte[]> result=new List<byte[]>();if(m.Black)return result;
   for(int i=0;i<count&&!stop();i++){
    double at=m.Seconds*(i+0.5)/count;
    byte[] pixels=new byte[ThumbWidth*ThumbHeight*3];int read=0;
    Pipes.Read(ffmpeg,JoinPlanner.Still(m,at,ThumbWidth,ThumbHeight),stop,delegate(Stream s){read=Pipes.Fill(s,pixels,pixels.Length);});
    result.Add(read==pixels.Length?pixels:null);
   }
   return result;
  }
  // Peak per 10 ms of the first audio track, 0..1.
  public static float[] Waveform(string ffmpeg,SourceMedia m,Func<bool> stop){
   if(m.Channels==0||m.Sounds.Count>0&&m.Sounds.TrueForAll(delegate(SoundFile s){return s.Silent;}))return new float[0];
   List<float> peaks=new List<float>();
   Pipes.Read(ffmpeg,JoinPlanner.Waveform(m),stop,delegate(Stream s){
    byte[] block=new byte[160];
    while(!stop()&&Pipes.Fill(s,block,160)==160){
     int peak=0;for(int i=0;i<160;i+=2){int v=Math.Abs((int)BitConverter.ToInt16(block,i));if(v>peak)peak=v;}
     peaks.Add(peak/32768f);
    }
   });
   return peaks.ToArray();
  }
 }
}
