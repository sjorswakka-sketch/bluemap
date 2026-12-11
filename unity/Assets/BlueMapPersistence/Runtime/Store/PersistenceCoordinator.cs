using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using BlueMapMigration.Foundation;
using BlueMapMigration.Player;

namespace BlueMapMigration.Persistence
{
    // Technical previews never save their walking state. Real route sessions use an
    // explicit separate profile, retaining the imported profile and every old revision.
    public sealed class PersistenceCoordinator : IDisposable
    {
        readonly FoundationWorldRepository repository;
        readonly PlayerInputSource input;
        readonly PersistenceStore store;
        bool applying;
        PersistenceRevision current;
        /// <summary>The open revision. While a background save is still outstanding, reading it first waits for that save (Flush), so it is always the last written adventure.</summary>
        public PersistenceRevision Current {get{if(busy)Flush();return current;}private set=>current=value;}
        public LegacyPreferences Preferences {get;private set;} = new LegacyPreferences();
        public string SourceDirectory {get;set;} = PersistencePaths.LegacyDefault;
        public string Status {get;private set;} = "Kies een Godot-opslagmap en importeer een veilige kopie, of open een Unity-profiel.";
        public IReadOnlyList<string> Profiles {get;private set;} = Array.Empty<string>();
        public bool HasProfile => current != null;
        public bool IsRouteProfile => current!=null&&current.Snapshot.Preferences.TryGet("routeBranch",out var branch)&&branch.TryGet("schemaVersion",out var version)&&version.Kind=="int"&&version.AsInt64()==1;
        public event Action PreferencesChanged;
        public PersistenceCoordinator(FoundationWorldRepository repository,PlayerInputSource input,string root)
        {
            this.repository=repository;this.input=input;store=new PersistenceStore(root);
            input.BindingsChanged+=BindingsChanged;RefreshProfiles();
        }
        bool Try(Action action)
        {try{action();return true;}catch(Exception error)when(error is System.IO.IOException||error is System.IO.InvalidDataException||error is FormatException||error is UnauthorizedAccessException||error is OverflowException||error is ArgumentException){Status="Niet gewijzigd: "+error.Message;return false;}}
        public bool RefreshProfiles()=>Try(()=>{Profiles=store.ProfileIds();});
        public PersistenceSnapshot Convert(LegacySourceSet source)
        {
            var importer=new LegacySaveImporter(repository);
            var settings=LegacySettingsBundle.Decode(source.Get("settings.cfg"),source.Get("controls.cfg"),source.Get("meta.cfg"),source.Get("ng_plus.cfg"),input,importer,Environment.GetEnvironmentVariable("BLUEMAP_LANG"),System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            var save=source.Get("savegame.json");
            var imported=importer.Import(save??PersistencePaths.Utf8.GetBytes("{}"),settings.Achievements);
            var preferences=PersistenceStore.Obj(("audioLanguage",settings.Preferences.ToValue()),("bindings",settings.Bindings),("achievements",settings.Achievements),("ngMeta",settings.NgMeta));
            // Source normalization owns the 34 known fields. Future top-level data remains
            // inert ordinary JSON alongside them, as well as in the exact source bytes.
            var fields=imported.State.Snapshot().Entries.ToDictionary(pair=>pair.Key.AsString(),pair=>pair.Value,StringComparer.Ordinal);
            if(save!=null)
            {
                var raw=PersistencePaths.Json(save);
                if(raw.Kind=="object"||raw.Kind=="dictionary")foreach(var pair in raw.Entries)if(!fields.ContainsKey(pair.Key.AsString()))fields.Add(pair.Key.AsString(),pair.Value);
            }
            return new PersistenceSnapshot(FoundationValue.Object(fields),preferences,source.CopyFiles(),settings.Diagnostics.Concat(imported.Warnings));
        }
        public bool ImportSource(string directory)=>Try(()=>
        {
            Flush();SourceDirectory=directory;var source=LegacySourceSet.Read(directory);
            // Validate the entire projected profile before making it the active one.
            var candidate=store.Import(source,Convert);Apply(candidate);Profiles=store.ProfileIds();
            Status="Veilige kopie geopend. Originele Godot-bestanden zijn ongewijzigd; "+candidate.Snapshot.State.Require("map").AsString()+", "+candidate.Snapshot.State.Require("coins").AsInt64()+" munten. "+candidate.Snapshot.Warnings.Count+" aandachtspunten.";
        });
        public bool OpenProfile(string profile)=>Try(()=>{Flush();Apply(store.Load(profile));Status="Unity-profiel geopend. Voortgang en originele bestanden zijn bewaard.";});
        public bool CreateRouteCopy(FoundationValue state,bool copyAdventure)=>Try(()=>
        {
            Flush();PersistenceSnapshot.ValidateState(state);
            if(copyAdventure&&Current==null)throw new System.IO.IOException("Open eerst een profiel om een speelkopie te maken.");
            var parent=Current;
            FoundationValue preferences;
            if(parent!=null)preferences=parent.Snapshot.Preferences;
            else
            {
                var defaults=LegacySettingsBundle.Decode(null,null,null,null,input,new LegacySaveImporter(repository),Preferences.Locale,"nl");
                preferences=PersistenceStore.Obj(("audioLanguage",Preferences.ToValue()),("bindings",LegacySettingsBundle.BindingValue(input)),("achievements",defaults.Achievements),("ngMeta",defaults.NgMeta));
            }
            var fields=preferences.Entries.ToDictionary(pair=>pair.Key.AsString(),pair=>pair.Value,StringComparer.Ordinal);
            fields["routeBranch"]=PersistenceStore.Obj(("schemaVersion",FoundationValue.Integer(1)),("mode",FoundationValue.StringValue(copyAdventure?"copy":"new")),("parentProfile",FoundationValue.StringValue(parent?.ProfileId??"")),("parentRevision",FoundationValue.StringValue(parent?.RevisionId??"")),("sourceMap",parent?.Snapshot.State.Require("map")??state.Require("map")),("sourcePosition",parent?.Snapshot.State.Require("pos")??state.Require("pos")));
            var originals=copyAdventure?parent.Snapshot.CopyOriginals():new Dictionary<string,byte[]>(StringComparer.Ordinal);
            string origin=copyAdventure?parent.Snapshot.Origin:"unity";
            var snapshot=new PersistenceSnapshot(state,FoundationValue.Object(fields),originals,copyAdventure?parent.Snapshot.Warnings:null,origin);
            var candidate=store.Commit("route-"+Guid.NewGuid().ToString("N"),snapshot,null);
            Apply(candidate);Profiles=store.ProfileIds();Status=copyAdventure?"Aparte speelkopie gemaakt; het oorspronkelijke profiel blijft behouden.":"Nieuw avontuur gestart in een apart Unity-profiel.";
        });
        public bool SaveAdventure(FoundationValue state,Action<PersistenceWriteStage> fault=null)=>Try(()=>
        {
            Flush();if(!IsRouteProfile)throw new System.IO.IOException("Een avontuur kan alleen in een aparte speelkopie worden bewaard.");
            var snapshot=Current.Snapshot.WithState(state);
            Current=store.Commit(Current.ProfileId,snapshot,Current.RevisionId,fault);
            Status="Je avontuur is opgeslagen. De vorige bewaarkopie blijft beschikbaar.";
        });
        // Background writer. Off by default, so every save stays synchronous (probes and automated runs keep it off).
        // The game turns it on for player play: SaveInBackground takes the immutable state value on the main thread and
        // one pool thread commits it with the same Commit (same file format, verification, stale-writer check and
        // corrupt-or-replace rules). Requests made while a write is running coalesce: only the newest state is written.
        // Results, Status and callbacks reach the main thread only through Poll() or Flush(); nothing Unity runs off it.
        sealed class WriteJob {public string Profile;public FoundationValue State;public readonly List<Action<bool>> Done=new List<Action<bool>>();}
        sealed class WriteResult {public WriteJob Job;public PersistenceRevision Revision;public string Error;public ExceptionDispatchInfo Fault;}
        readonly object gate=new object();
        readonly Queue<WriteResult> finished=new Queue<WriteResult>();
        WriteJob pending;bool draining;PersistenceRevision head;
        volatile bool busy;
        /// <summary>When false (the default) SaveInBackground saves synchronously, exactly like SaveAdventure. Keep it false when Automated.</summary>
        public bool BackgroundWrites {get;set;}
        /// <summary>True while a background save is queued, being written, or finished but not yet applied by Poll/Flush (show the disk icon).</summary>
        public bool SavePending=>busy;
        /// <summary>Background saves written so far, and the Status text of the last failed one ("" after a success).</summary>
        public int BackgroundSaves {get;private set;}
        public string LastSaveError {get;private set;}="";
        /// <summary>
        /// Saves the adventure without blocking the frame when BackgroundWrites is on. Returns false when the save is refused
        /// right away (no route profile, null state; completed(false) has then been called and Status says why); true when it
        /// is queued. completed(saved) runs later on the main thread from Poll() or Flush(), with Status set as SaveAdventure would.
        /// With BackgroundWrites off it is SaveAdventure, and completed runs before it returns.
        /// </summary>
        public bool SaveInBackground(FoundationValue state,Action<bool> completed=null)
        {
            if(!BackgroundWrites){bool saved=SaveAdventure(state);completed?.Invoke(saved);return saved;}
            Poll();
            if(!Try(()=>{if(!IsRouteProfile)throw new System.IO.IOException("Een avontuur kan alleen in een aparte speelkopie worden bewaard.");if(state==null)throw new ArgumentNullException(nameof(state));}))
            {completed?.Invoke(false);return false;}
            bool start=false;
            lock(gate)
            {
                if(!draining&&pending==null&&finished.Count==0)head=current;
                if(pending==null)pending=new WriteJob{Profile=current.ProfileId};
                pending.State=state;if(completed!=null)pending.Done.Add(completed);
                busy=true;if(!draining){draining=true;start=true;}
            }
            if(start&&!ThreadPool.QueueUserWorkItem(_=>Drain()))Drain();
            return true;
        }
        void Drain()
        {
            while(true)
            {
                WriteJob job;PersistenceRevision basis;
                lock(gate){job=pending;pending=null;if(job==null){draining=false;Monitor.PulseAll(gate);return;}basis=head;}
                var result=new WriteResult{Job=job};
                try
                {
                    if(basis==null||basis.ProfileId!=job.Profile)throw new System.IO.IOException("Dit profiel is intussen gewijzigd. Open het opnieuw.");
                    result.Revision=store.Commit(job.Profile,basis.Snapshot.WithState(job.State),basis.RevisionId);
                }
                catch(Exception error)when(error is System.IO.IOException||error is System.IO.InvalidDataException||error is FormatException||error is UnauthorizedAccessException||error is OverflowException||error is ArgumentException){result.Error=error.Message;}
                catch(Exception error){result.Fault=ExceptionDispatchInfo.Capture(error);}
                lock(gate){if(result.Revision!=null)head=result.Revision;finished.Enqueue(result);Monitor.PulseAll(gate);}
            }
        }
        /// <summary>Applies finished background saves on the main thread (Current, Status, callbacks). Cheap when idle; call once per frame.</summary>
        public void Poll()
        {
            if(!busy)return;
            WriteResult[] done;
            lock(gate){done=finished.Count==0?null:finished.ToArray();finished.Clear();busy=draining||pending!=null;}
            if(done==null)return;
            ExceptionDispatchInfo fault=null;var callbacks=new List<(Action<bool> callback,bool saved)>();
            foreach(var result in done)
            {
                bool saved=result.Revision!=null;
                if(saved){if(current!=null&&current.ProfileId==result.Revision.ProfileId)current=result.Revision;BackgroundSaves++;LastSaveError="";Status="Je avontuur is opgeslagen. De vorige bewaarkopie blijft beschikbaar.";}
                else if(result.Error!=null){Status="Niet gewijzigd: "+result.Error;LastSaveError=Status;}
                else if(fault==null)fault=result.Fault;
                foreach(var callback in result.Job.Done)callbacks.Add((callback,saved));
            }
            foreach(var (callback,saved) in callbacks)callback(saved);
            // An unexpected error (not an ordinary save failure) is rethrown here, as the synchronous save would have thrown it.
            fault?.Throw();
        }
        /// <summary>
        /// Blocks until every queued background save is written and applied (quitting, profile switch, probes). Every synchronous
        /// operation of this coordinator, and reading Current, flushes first. Returns false if the timeout ran out first.
        /// </summary>
        public bool Flush(int timeoutMilliseconds=Timeout.Infinite)
        {
            if(!busy)return true;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            lock(gate)
            {
                while(draining||pending!=null)
                {
                    int wait=timeoutMilliseconds==Timeout.Infinite?Timeout.Infinite:Math.Max(0,timeoutMilliseconds-(int)clock.ElapsedMilliseconds);
                    if(wait==0||!Monitor.Wait(gate,wait)){if(draining||pending!=null)return false;}
                }
            }
            Poll();return true;
        }
        public bool ReloadAdventure()=>Try(()=>
        {Flush();if(!IsRouteProfile)throw new System.IO.IOException("Open eerst een speelprofiel.");Apply(store.Load(Current.ProfileId));Status="Opgeslagen avontuur geladen.";});
        public bool RecoverPrevious()=>Try(()=>
        {
            Flush();if(Current==null)throw new System.IO.IOException("Open eerst een profiel.");
            var previous=store.Revisions(Current.ProfileId).FirstOrDefault(value=>value.RevisionId!=Current.RevisionId&&StringComparer.Ordinal.Compare(value.CreatedUtc,Current.CreatedUtc)<0);
            if(previous==null)throw new System.IO.IOException("Er is nog geen eerdere bewaarkopie.");
            Apply(store.Recover(Current.ProfileId,previous.RevisionId,Validate));Status="Eerdere bewaarkopie hersteld; de nieuwste "+PersistenceStore.KeepRevisions+" kopieën blijven bewaard.";
        });
        public bool RecoverProfile(string profile)=>Try(()=>
        {
            Flush();var revision=store.Revisions(profile).FirstOrDefault();if(revision==null)throw new System.IO.IOException("Geen geldige bewaarkopie gevonden.");
            Apply(store.Recover(profile,revision.RevisionId,Validate));Status="Geldige bewaarkopie geopend; beschadigde gegevens zijn behouden.";
        });
        void Apply(PersistenceRevision revision)
        {
            Validate(revision);
            var preferences=LegacyPreferences.FromValue(revision.Snapshot.Preferences.Require("audioLanguage"));
            applying=true;try{LegacySettingsBundle.ApplyBindingValue(input,revision.Snapshot.Preferences.Require("bindings"));Current=revision;Preferences=preferences;}finally{applying=false;}
            PreferencesChanged?.Invoke();
        }
        static void Validate(PersistenceRevision revision)
        {
            LegacyPreferences.FromValue(revision.Snapshot.Preferences.Require("audioLanguage"));
            using(var validation=new PlayerInputSource())LegacySettingsBundle.ApplyBindingValue(validation,revision.Snapshot.Preferences.Require("bindings"));
        }
        FoundationValue Updated(LegacyPreferences preference,bool bindingsChanged)
        {
            var fields=Current.Snapshot.Preferences.Entries.ToDictionary(pair=>pair.Key.AsString(),pair=>pair.Value,StringComparer.Ordinal);
            var audio=fields["audioLanguage"].Entries.ToDictionary(pair=>pair.Key.AsString(),pair=>pair.Value,StringComparer.Ordinal);
            foreach(var pair in preference.ToValue().Entries)audio[pair.Key.AsString()]=pair.Value;
            fields["audioLanguage"]=FoundationValue.Object(audio);if(bindingsChanged)fields["bindings"]=LegacySettingsBundle.BindingValue(input);return FoundationValue.Object(fields);
        }
        public bool SetPreferences(LegacyPreferences preferences)=>StorePreferences(preferences,false);
        /// <summary>What the game remembers of finished rounds (New Game+); null without a profile.</summary>
        public FoundationValue NgMeta=>current!=null&&current.Snapshot.Preferences.TryGet("ngMeta",out var meta)?meta:null;
        public bool SetNgMeta(FoundationValue meta)=>Try(()=>
        {
            Flush();if(Current==null)throw new System.IO.IOException("Open eerst een profiel.");if(meta==null)throw new ArgumentNullException(nameof(meta));
            var fields=Current.Snapshot.Preferences.Entries.ToDictionary(pair=>pair.Key.AsString(),pair=>pair.Value,StringComparer.Ordinal);fields["ngMeta"]=meta;
            Current=store.SavePreferences(Current,FoundationValue.Object(fields));
        });
        /// <summary>The adventure that was saved last, or null when there is none yet.</summary>
        public string LatestRouteProfile()
        {
            Flush();string best=null,stamp="";
            foreach(string id in store.ProfileIds())
            {
                if(!id.StartsWith("route-",StringComparison.Ordinal))continue;
                // Only the pointer, the package hash and profile.json are read; the adventure is not unpacked.
                try{var head=store.ReadHeader(id);if(best==null||String.CompareOrdinal(head.CreatedUtc??"",stamp)>0){best=id;stamp=head.CreatedUtc??"";}}
                catch(Exception error)when(error is System.IO.IOException||error is System.IO.InvalidDataException||error is FormatException){}
            }
            return best;
        }
        public string LastExportDirectory {get;private set;}="";
        public LegacySaveExport LastExport {get;private set;}
        /// <summary>A new folder next to the Unity profiles; never a Godot save folder.</summary>
        public string NextExportDirectory()=>System.IO.Path.Combine(System.IO.Path.GetDirectoryName(store.Root)??store.Root,"GodotExport",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",System.Globalization.CultureInfo.InvariantCulture));
        /// <summary>Writes the open profile in the form the Godot game reads, into a new folder of its own.</summary>
        public bool ExportForGodot(string directory=null)=>Try(()=>
        {
            Flush();if(Current==null)throw new System.IO.IOException("Open eerst een profiel.");
            string target=String.IsNullOrEmpty(directory)?NextExportDirectory():directory;
            LastExport=LegacyProfileExporter.Write(Current.Snapshot,target);LastExportDirectory=PersistencePaths.Checked(target);
            Status="Kopie voor de Godot-game gemaakt in: "+LastExportDirectory+(LastExport.UnknownToGodot.Count==0?"":"  (onbekend voor Godot: "+String.Join(", ",LastExport.UnknownToGodot)+")");
        });
        bool StorePreferences(LegacyPreferences preferences,bool bindingsChanged)=>Try(()=>
        {
            Flush();if(Current!=null)Current=store.SavePreferences(Current,Updated(preferences,bindingsChanged));
            Preferences=preferences;PreferencesChanged?.Invoke();Status=Current==null?"Tijdelijk toegepast; importeer of open een profiel om instellingen te bewaren.":"Instellingen opgeslagen in een nieuwe bewaarkopie.";
        });
        void BindingsChanged()
        {
            if(applying)return;
            if(!StorePreferences(Preferences,true)&&Current!=null)
            {applying=true;try{LegacySettingsBundle.ApplyBindingValue(input,Current.Snapshot.Preferences.Require("bindings"));}finally{applying=false;}}
        }
        public void Dispose(){try{Flush();}finally{input.BindingsChanged-=BindingsChanged;}}
    }
}
