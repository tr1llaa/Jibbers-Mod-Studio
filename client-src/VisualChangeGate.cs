namespace MultiplayerProtocol;
public sealed class VisualChangeGate {
    string? pending;
    double since;
    public bool Ready(string? key,double now,double stableSeconds){
        if(key==null){pending=null;return false;}
        if(!string.Equals(pending,key,StringComparison.Ordinal)){pending=key;since=now;return stableSeconds<=0;}
        return now-since>=stableSeconds;
    }
    public void Reset(){pending=null;since=0;}
}
