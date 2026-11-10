using System;
using System.Collections.Generic;
namespace BotTraversal.Core
{
    // Admission only: no movement writer, native success or route-debt mutation.
    // An exact bot/mission/step ticket is released by semantic completion/cancellation.
    internal sealed class FollowerPortalAdmission
    {
        internal sealed class Ticket
        {
            internal string Bot;internal int Mission,Step;internal long ClaimSerial;
            internal string CompletedBot;internal int CompletedMission,CompletedStep=-1;internal bool LastAdmissionContinued;
            internal double X,Y,Z,DX,DZ,ReadyAt;
            // RC162: a head whose body physically cleared the entry keeps permission for ITS step
            // while the next bot is admitted behind it.
            internal string ReleasedBot;internal int ReleasedMission,ReleasedStep=-1;
            internal bool SamePortal(double x,double y,double z,double dx,double dz)
                => (X-x)*(X-x)+(Z-z)*(Z-z)<=1.0&&Math.Abs(Y-y)<=.65&&DX*dx+DZ*dz>=.85;
        }
        private readonly List<Ticket> portals=new List<Ticket>();
        private long claimSequence;
        internal const double CompletionSpacingSeconds=.5;   // RC162: was 1.0 s after semantic completion
        internal const double CancelSpacingSeconds=1.0;
        internal bool Owns(string bot,int mission,int step)=>portals.Exists(p=>p.Bot==bot&&p.Mission==mission&&p.Step==step||
            p.ReleasedBot==bot&&p.ReleasedMission==mission&&p.ReleasedStep==step);
        // RC162: physical clearance along the canonical passage axis (metres past the entry anchor).
        internal static bool HeadPhysicallyCleared(double forwardPastEntry,double lateral,double clearance,bool headReturning)
            => Finite(forwardPastEntry)&&Finite(lateral)&&Finite(clearance)&&!headReturning&&
                forwardPastEntry>=clearance&&lateral<=2.5;
        // RC163: a body inside the corridor / on the landing still blocks the next bot when pass-through
        // is off (RC162 raid, 4 bots). Release only once the head is past the EXIT plus a margin.
        internal const double ExitClearanceMargin=1.0;
        internal static double ClearanceFor(string kind,double passageSpan)
        {
            double span=Finite(passageSpan)&&passageSpan>0?passageSpan:1.2;
            return span+ExitClearanceMargin;
        }
        // RC163: a queue head physically blocked by another follower's body is waiting, not failing.
        internal const double BodyBlockedPatienceSeconds=10;
        internal static bool HeadBodyBlockedPatience(bool blockedByBody,double secondsSinceAdmitted)
            => blockedByBody&&Finite(secondsSinceAdmitted)&&secondsSinceAdmitted>=0&&secondsSinceAdmitted<BodyBlockedPatienceSeconds;
        // Hands the ticket to the next eligible bot while the cleared head keeps its own step.
        internal bool ReleaseClearedHead(double x,double y,double z,double dx,double dz,double now)
        {
            var p=portals.Find(t=>t.SamePortal(x,y,z,dx,dz));
            if(p==null||p.Bot==null||!Finite(now))return false;
            p.ReleasedBot=p.Bot;p.ReleasedMission=p.Mission;p.ReleasedStep=p.Step;
            p.CompletedBot=p.Bot;p.CompletedMission=p.Mission;p.CompletedStep=p.Step;
            p.Bot=null;p.ReadyAt=now+CompletionSpacingSeconds;return true;
        }
        internal static bool InWindow(double distance,bool participating)=>Finite(distance)&&distance>=0&&distance<=(participating?7:5);
        private static bool Finite(double n)=>!double.IsNaN(n)&&!double.IsInfinity(n);
        internal static bool Closer(double candidate,string candidateId,double own,string ownId)
            => Finite(candidate)&&Finite(own)&&candidate>=0&&own>=0&&
                (candidate<own-.02||Math.Abs(candidate-own)<=.02&&string.CompareOrdinal(candidateId,ownId)<0);
        internal bool Admit(string bot,int mission,int step,double x,double y,double z,double dx,double dz,
            double now,bool nearest,Func<string,int,int,bool> live)
        {
            if(string.IsNullOrEmpty(bot)||mission<=0||step<0||!Finite(now)||now<0||!Finite(x)||!Finite(y)||!Finite(z)||
                !Finite(dx)||!Finite(dz)||dx*dx+dz*dz<.5||live==null||!live(bot,mission,step))return false;
            portals.RemoveAll(p=>p.Bot==null&&p.ReleasedBot==null&&now>=p.ReadyAt+2);
            var p=portals.Find(t=>t.SamePortal(x,y,z,dx,dz));
            if(p!=null&&p.ReleasedBot==bot&&p.ReleasedMission==mission&&p.ReleasedStep==step)return true; // RC162
            if(p!=null&&p.ReleasedBot!=null&&!live(p.ReleasedBot,p.ReleasedMission,p.ReleasedStep)){p.ReleasedBot=null;p.ReleasedStep=-1;}
            if(p!=null&&p.Bot!=null&&!live(p.Bot,p.Mission,p.Step)){p.Bot=null;p.ReadyAt=now+CancelSpacingSeconds;}
            if(p!=null&&p.Bot!=null)return p.Bot==bot&&p.Mission==mission&&p.Step==step;
            bool continuing=p!=null&&p.Bot==null&&now<p.ReadyAt&&p.CompletedBot==bot&&
                p.CompletedMission==mission&&step==p.CompletedStep+1;
            if((!nearest&&!continuing)||(p!=null&&now<p.ReadyAt&&!continuing))return false;
            if(p==null){p=new Ticket{X=x,Y=y,Z=z,DX=dx,DZ=dz};portals.Add(p);}
            p.Bot=bot;p.Mission=mission;p.Step=step;p.LastAdmissionContinued=continuing;p.ClaimSerial=++claimSequence;
            p.CompletedBot=null;p.CompletedMission=0;p.CompletedStep=-1;return true;
        }
        internal Ticket Inspect(double x,double y,double z,double dx,double dz)
            => portals.Find(t=>t.SamePortal(x,y,z,dx,dz));
        internal static bool HeadStalled(double now,double admitted,double progress,bool active,bool failure,bool measuredCorridor=false)
            => Finite(now)&&Finite(admitted)&&Finite(progress)&&!active&&!failure&&admitted>=0&&
                (now-progress>4||!measuredCorridor&&now-admitted>8);
        internal void Complete(string bot,int mission,int step,double now)
        {foreach(var p in portals)
            {
                if(p.ReleasedBot==bot&&p.ReleasedMission==mission&&p.ReleasedStep==step){p.ReleasedBot=null;p.ReleasedStep=-1;}
                if(p.Bot==bot&&p.Mission==mission&&p.Step==step){p.CompletedBot=bot;p.CompletedMission=mission;p.CompletedStep=step;p.Bot=null;p.ReadyAt=now+CompletionSpacingSeconds;}
            }}
        internal void Cancel(string bot,double now)
        {foreach(var p in portals){if(p.ReleasedBot==bot){p.ReleasedBot=null;p.ReleasedStep=-1;}if(p.Bot==bot){p.Bot=null;p.ReadyAt=now+CancelSpacingSeconds;}}}
        internal void Clear()=>portals.Clear();
        // RC165: read-only view of portals that a bot currently holds or has just cleared (collision yield
        // keeps these lanes free). Copies references into the caller's list; never mutates a ticket.
        internal void CopyActive(List<Ticket> into){if(into==null)return;foreach(var p in portals)if(p.Bot!=null||p.ReleasedBot!=null)into.Add(p);}
    }
}
