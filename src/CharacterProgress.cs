using System;

namespace Orbit {
    // Lives in State, so a quota observation and its XP are saved in one atomic write.
    public sealed class CharacterProgress {
        public bool Angel;
        public long HellXP, AngelXP;
        // Version 1.9.2 kept only these records when starting the other path.
        public long BestHellXP, BestAngelXP;
        public bool BranchChosen;
        public long PendingXP;
        internal const int Stages=10;
        const int ResetToleranceSeconds=60;
        static long Add(long a,long b){
            b=Math.Max(0,b);
            return Math.Min(Math.Max(0,a),long.MaxValue-b)+b;
        }
        // Old versions credited each usage delta to just one of the two paths.
        // Hold both balances until the user explicitly confirms the first path.
        internal long XP { get {return BranchChosen?Math.Max(0,Angel?AngelXP:HellXP):Add(Add(HellXP,AngelXP),PendingXP);} }
        internal CharacterProgress Choose(bool angel){
            if(BranchChosen)throw new InvalidOperationException(Lang.T("Ветка уже выбрана."));
            long total=XP;
            return new CharacterProgress{Angel=angel,BranchChosen=true,HellXP=angel?0:total,AngelXP=angel?total:0};
        }
        internal static int Threshold(int stage){
            if(stage<1 || stage>Stages)throw new ArgumentOutOfRangeException("stage");
            return 25*(stage-1)*(stage-1);
        }
        internal int Stage {
            get {
                int level=1;
                while(level<Stages && XP>=Threshold(level+1))level++;
                return level;
            }
        }
        internal bool CanChangePath {get{return BranchChosen && Stage==Stages;}}
        internal long CompletedXP(bool angel){
            if(!BranchChosen)return 0;
            long score=angel?Math.Max(AngelXP,BestAngelXP):Math.Max(HellXP,BestHellXP);
            return score>=Threshold(Stages)?score:0;
        }
        internal bool BothCompleted {get{return CompletedXP(false)>0 && CompletedXP(true)>0;}}
        internal void RestoreCompletedPaths(){
            // These are two snapshots of each balance, never two grants of XP.
            // Recover even a 1.9.2 save made after starting a third run at zero.
            if(!BranchChosen)return;
            HellXP=Math.Max(HellXP,CompletedXP(false));
            AngelXP=Math.Max(AngelXP,CompletedXP(true));
        }
        internal CharacterProgress OtherPath(){
            if(!CanChangePath)throw new InvalidOperationException(Lang.T("Сменить ветку можно на 10-й стадии."));
            long hell=CompletedXP(false),angel=CompletedXP(true);
            return new CharacterProgress{
                BranchChosen=true,Angel=!Angel,
                HellXP=hell,AngelXP=angel,BestHellXP=hell,BestAngelXP=angel
            };
        }

        // Only use confirmed five-hour readings. Weekly readings overlap the same
        // usage. A missing window, an old reply or a redraw cannot earn XP.
        internal void Observe(Profile profile,int remaining,long reset,long now){
            if(remaining<0 || remaining>100 || now<=0 || reset<0 || (reset>0 && reset<=now))return;
            var prior=profile.CharacterWindow;
            if(prior!=null && prior.Observed>now)return;
            int earned=0;
            if(prior!=null && prior.Known()){
                // A reset estimate can move a few seconds while a response is in flight.
                // Repeated snapshots near expiry still belong to the same five-hour window.
                bool expired=prior.Reset>0 && prior.Reset<=now;
                bool drift=expired && reset>now && reset-prior.Reset<=ResetToleranceSeconds;
                // The server can already report replenishment just before the local
                // countdown finishes. Require both a refill and a new deadline.
                bool early=prior.Reset>now && prior.Reset-now<=ResetToleranceSeconds &&
                    remaining>prior.Remaining && reset-prior.Reset>ResetToleranceSeconds;
                if((expired && !drift) || early){
                    // The last window ended. Count only the usage directly reported
                    // in the new window. Never estimate any missed cycles.
                    if(reset>now)earned=100-remaining;
                }else if(prior.Reset>0 || (now-prior.Observed<5*3600 && remaining!=100)){
                    // Keep the low-water mark across corrections and drifting reset times.
                    earned=Math.Max(0,prior.Remaining-remaining);
                    remaining=Math.Min(remaining,prior.Remaining);
                    if(reset<=0)reset=prior.Reset;
                    // Repeated reads without a timer must not extend an empty window forever.
                    if(reset==0 && earned==0)return;
                }
            }
            profile.CharacterWindow=new LimitReading(remaining,reset,now);
            if(earned==0)return;
            if(!BranchChosen)PendingXP=Add(PendingXP,earned);
            else if(Angel)AngelXP=Add(AngelXP,earned);
            else HellXP=Add(HellXP,earned);
        }
    }
}
