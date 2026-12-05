using UnityEngine;
using Object = UnityEngine.Object;

// Local-only audio capability probe. Never sends or saves microphone audio.
public sealed partial class MenuPlugin {
 static AudioClip? voiceProbeClip;
 static AudioSource? voiceProbeSource;
 static GameObject? voiceProbeObject;
 static string? voiceProbeDevice;
 static bool voiceProbeRecording;
 static float voiceProbeDeadline;
 static string voiceProbeStatus = "Idle";
 static void VoiceProbeRows() {
  Add("VOICE TEST / record 3 seconds locally", VoiceProbeStart);
  Add("VOICE TEST / stop and discard", ()=>VoiceProbeStop("Stopped"));
 }
 static void VoiceProbeStart() {
  VoiceProbeStop("Idle");
  try {
   var devices=Microphone.devices;
   if(devices==null||devices.Length==0) {message="No microphone detected.";return;}
   voiceProbeDevice=devices[0];
   voiceProbeRecording=true;
   voiceProbeClip=Microphone.Start(voiceProbeDevice,false,3,48000);
   if(voiceProbeClip==null) throw new InvalidOperationException("Microphone returned no clip.");
   voiceProbeDeadline=Time.realtimeSinceStartup+3.2f;
   voiceProbeStatus="Recording";
   message="Recording for 3 seconds; local playback follows. Keep menu open.";
   L.LogInfo("VOICE_PROBE_RECORD_START");
  } catch(Exception e) {VoiceProbeStop("Unavailable");message="Voice test unavailable: "+e.Message;L.LogWarning("VOICE_PROBE_START_ERROR "+e.GetType().Name);}
 }
 static void VoiceProbeTick(bool focused) {
  if(!voiceProbeRecording && voiceProbeSource==null)return;
  try {
   if(!focused||!open||tab!=4||lastScene!=3) {VoiceProbeStop("Cancelled");return;}
   if(voiceProbeRecording && Time.realtimeSinceStartup>=voiceProbeDeadline) {
    Microphone.End(voiceProbeDevice);
    voiceProbeRecording=false;
    voiceProbeObject=new GameObject("Jibbers local voice test");
    voiceProbeSource=voiceProbeObject.AddComponent<AudioSource>();
    voiceProbeSource.playOnAwake=false;voiceProbeSource.loop=false;
    voiceProbeSource.spatialBlend=0;voiceProbeSource.volume=.5f;
    voiceProbeSource.clip=voiceProbeClip;
    voiceProbeSource.Play();
    voiceProbeDeadline=Time.realtimeSinceStartup+4f;
    voiceProbeStatus="Playback";message="Playing local microphone test.";
    L.LogInfo("VOICE_PROBE_PLAYBACK_START");
    PaintRows();
   } else if(!voiceProbeRecording && Time.realtimeSinceStartup>=voiceProbeDeadline) {
    VoiceProbeStop("Complete");message="Voice test finished. No recording retained.";PaintRows();
   }
  } catch(Exception e) {VoiceProbeStop("Unavailable");L.LogWarning("VOICE_PROBE_TICK_ERROR "+e.GetType().Name);}
 }
 static void VoiceProbeStop(string state) {
  if(voiceProbeRecording)try{Microphone.End(voiceProbeDevice);}catch{}
  voiceProbeRecording=false;voiceProbeDevice=null;
  try{if(voiceProbeSource!=null){voiceProbeSource.Stop();voiceProbeSource.clip=null;}}catch{}
  try{if(voiceProbeObject!=null)Object.Destroy(voiceProbeObject);}catch{}
  try{if(voiceProbeClip!=null)Object.Destroy(voiceProbeClip);}catch{}
  voiceProbeSource=null;voiceProbeObject=null;voiceProbeClip=null;voiceProbeStatus=state;
 }
}
