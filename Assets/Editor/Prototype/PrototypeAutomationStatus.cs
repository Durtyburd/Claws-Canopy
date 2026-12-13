using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>Called by the RecoveryYardBuilder request poll for refresh and just before its explicit build.
    /// SessionState carries the pending refresh across Unity compilation domain reloads; scene work is never saved here.
    /// </summary>
    [InitializeOnLoad]
    public static class PrototypeAutomationStatus
    {
        private const string PendingKey = "ClawCanopy.Automation.RefreshPending";
        private const string CompleteKey = "ClawCanopy.Automation.CompilationComplete";
        private const string CountKey = "ClawCanopy.Automation.CompilationErrorCount";
        private const string ErrorsKey = "ClawCanopy.Automation.CompilationErrors";
        private static readonly string ResultPath = Path.GetFullPath("prototype-result.txt");
        private static bool _finishScheduled;
        static PrototypeAutomationStatus()
        {
            CompilationPipeline.assemblyCompilationFinished -= OnAssemblyFinished;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyFinished;
            CompilationPipeline.assemblyCompilationNotRequired -= OnAssemblyNotRequired;
            CompilationPipeline.assemblyCompilationNotRequired += OnAssemblyNotRequired;
            CompilationPipeline.compilationStarted -= OnCompilationStarted;
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            CompilationPipeline.compilationFinished -= OnCompilationFinished;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            EditorApplication.update -= TryFinish;
            EditorApplication.update += TryFinish;
            _finishScheduled = SessionState.GetBool(PendingKey, false);
        }
        /// <summary>Explicit milestone check: force compilation so unchanged scripts also yield a terminal event.</summary>
        public static void RequestCompilation()
        {
            SessionState.SetBool(PendingKey,true); SessionState.SetBool(CompleteKey,false);
            SessionState.SetInt(CountKey,0); SessionState.SetString(ErrorsKey,string.Empty); _finishScheduled=true;
            WriteResult("RUNNING","Waiting for explicit checkpoint C# compilation.");
            // Only this explicit checkpoint clears the script build cache. Normal editing remains
            // incremental; do not invoke the full checkpoint after every small art/code adjustment.
            EditorApplication.delayCall += () => { AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate); CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache); };
        }
        private static void OnCompilationStarted(object context) { SessionState.SetInt(CountKey,0); SessionState.SetString(ErrorsKey,string.Empty); SessionState.SetBool(CompleteKey,false); }
        // Unity can report only up-to-date assemblies when there is nothing to compile. This
        // remains gated on isCompiling/isUpdating below, so another assembly cannot finish early.
        private static void OnAssemblyNotRequired(string assemblyPath)
        { if(SessionState.GetBool(PendingKey,false)){SessionState.SetBool(CompleteKey,true);_finishScheduled=true;} }
        private static void OnAssemblyFinished(string assemblyPath,CompilerMessage[] messages)
        {
            if(messages==null)return; int count=SessionState.GetInt(CountKey,0); var errors=new StringBuilder(SessionState.GetString(ErrorsKey,string.Empty));
            foreach(var message in messages) if(message.type==CompilerMessageType.Error)
            { count++; errors.AppendLine($"{Path.GetFileName(assemblyPath)}({message.line},{message.column}): {message.message}"); }
            SessionState.SetInt(CountKey,count); SessionState.SetString(ErrorsKey,errors.ToString());
        }
        private static void OnCompilationFinished(object context)
        { if(SessionState.GetBool(PendingKey,false)){SessionState.SetBool(CompleteKey,true);_finishScheduled=true;} }
        private static void TryFinish()
        {
            if(!_finishScheduled||!SessionState.GetBool(PendingKey,false)||!SessionState.GetBool(CompleteKey,false)||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
            _finishScheduled=false; SessionState.SetBool(PendingKey,false); int count=SessionState.GetInt(CountKey,0); string errors=SessionState.GetString(ErrorsKey,string.Empty).Trim();
            bool failed=count>0||EditorUtility.scriptCompilationFailed;
            WriteResult(failed?"FAIL":"PASS",failed?$"Unity reports C# compilation failure ({count} captured error(s)).{Environment.NewLine}{errors}":"Incremental script compilation completed or was already up to date, with no C# errors.");
        }
        private static void WriteResult(string state,string detail)
        { try{File.WriteAllText(ResultPath,"refresh "+state+" "+DateTime.UtcNow.ToString("O")+Environment.NewLine+detail+Environment.NewLine);}catch(Exception e){Debug.LogError("Could not write refresh status: "+e);} }
        /// <summary>Reject builds with dirty loaded scenes or pending/failed script compilation, without saving scenes.</summary>
        public static void EnsureBuildReady()
        {
            var reasons=new StringBuilder();
            for(int i=0;i<SceneManager.sceneCount;i++)
            { Scene scene=SceneManager.GetSceneAt(i); if(scene.IsValid()&&scene.isLoaded&&scene.isDirty) reasons.AppendLine("Unsaved scene changes: "+(string.IsNullOrEmpty(scene.path)?scene.name:scene.path)); }
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||SessionState.GetBool(PendingKey,false)) reasons.AppendLine("Script compilation or asset update is pending.");
            if(EditorUtility.scriptCompilationFailed) reasons.AppendLine("Unity reports script compilation failure; inspect the Console.");
            int count=SessionState.GetInt(CountKey,0); string errors=SessionState.GetString(ErrorsKey,string.Empty).Trim();
            if(count>0)reasons.AppendLine($"Unity reports {count} C# compiler error(s):{Environment.NewLine}{errors}");
            if(reasons.Length>0)throw new InvalidOperationException("Build preflight blocked; resolve these issues without discarding scene work:"+Environment.NewLine+reasons);
        }
    }
}
