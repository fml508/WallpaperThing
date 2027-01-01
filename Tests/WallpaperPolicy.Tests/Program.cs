using WallpaperEngine.Services;
using WallpaperEngine.Services.Performance;
using WallpaperEngine.Services.Caching;
using System.Text.Json;

void Check(bool ok,string name)
{
    if (!ok) throw new Exception("FAIL: "+name);
    Console.WriteLine("PASS: "+name);
}
var settings = AppSettings.Parse("{}")!;
Check(!settings.Adaptive && settings.Rules.Length==0,"legacy custom profile");
settings.Profile = PerformanceProfile.Automatic;
Check(settings.Adaptive,"automatic profile");
settings.AdaptiveEnabled=false;
var play=new ApplicationRule("demo.exe",PlaybackAction.Run,true);
settings.Rules=new[]{play};
var copy=AppSettings.Parse(JsonSerializer.Serialize(settings))!;
Check(!copy.Adaptive && copy.Rules.Single()==play,"settings round trip");
copy.Rules=new[]{play,play with { Exe="DEMO.exe" }};
Check(!copy.ValidRules() && !AppSettings.ValidRule(play with { Action=(PlaybackAction)70 }),"invalid rules rejected");
Check(AdaptivePolicy.Resolve(settings,play,true,false,false,false,false,false)==PlaybackAction.Run,"foreground override");
Check(AdaptivePolicy.Resolve(settings,play,true,false,false,false,false,true)==PlaybackAction.Pause,"manual pause");
Check(AdaptivePolicy.Resolve(settings,play,true,false,true,false,false,false)==PlaybackAction.StopAndClear,"other fullscreen window");
Check(AdaptivePolicy.Resolve(settings,play,true,false,false,false,true,false)==PlaybackAction.StopAndClear,"display asleep");
Check(AdaptivePolicy.Resolve(settings,null,true,false,false,false,false,false)==PlaybackAction.Stop,"general action restored");
var policy=new AdaptivePolicy();
policy.Update(0,4000,96,-1,false);
policy.Update(9000,4000,96,-1,false);
Check(!policy.Conserve,"short load spike");
policy.Update(10000,4000,96,-1,false);
Check(policy.Conserve && policy.Percent==100,"sustained load only limits preload and frames");
policy.Update(11000,4000,20,-1,false);
policy.Update(31000,4000,20,-1,false);
Check(!policy.Conserve,"missing GPU counter allows recovery");
policy.Update(32000,4000,20,10,true);
Check(policy.Conserve,"battery");
var stop=new StopPolicy();
foreach (var (mode,ms) in new[]{(CacheRetention.OneMinute,60000),(CacheRetention.FiveMinutes,300000),
    (CacheRetention.FifteenMinutes,900000),(CacheRetention.ThirtyMinutes,1800000)})
{
    stop.Update(false,false,mode,0);
    Check(!stop.Update(true,false,mode,1) && !stop.Update(true,false,mode,ms) &&
        stop.Update(true,false,mode,ms+1) && !stop.Update(true,false,mode,ms+2),mode+" deadline once");
}
const long M=1048576;
var cache=new MediaRamCache(()=>4096*M);
cache.Configure(true,576);
policy=new AdaptivePolicy();
int clears=0, ticks=0;
for(long t=0;t<86400000;t+=500)
{
    long phase=t%600000;
    bool stopped=phase>=240000;
    if(t%2500==0)
    {
        policy.Update(t,phase<60000 ? 1200 : 4096,10,-1,false);
        cache.Adjust(policy.Percent,policy.Conserve);
        if(phase==30000 && cache.Stats.LimitBytes!=144*M) throw new Exception("shrink");
        if(phase==100000 && (policy.Conserve || cache.Stats.LimitBytes!=576*M)) throw new Exception("recovery");
    }
    bool was=cache.PlaybackStatus.Cleared;
    cache.UpdatePlayback(stopped,false,CacheRetention.Automatic,t);
    if (!was && cache.PlaybackStatus.Cleared) clears++;
    if (cache.PlaybackStatus.Cleared!=(phase>=540000)) throw new Exception("stop timing at "+t);
    ticks++;
}
Check(clears==144 && ticks==172800,"24 virtual hours, 172800 state ticks, 144 cache deadlines");
Check(cache.Stats.ResidentBytes==0 && cache.Stats.ActiveLeases==0,"no simulated media allocated");
