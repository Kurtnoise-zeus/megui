// ****************************************************************************
// 
// Copyright (C) 2005-2026 Doom9 & al
// 
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
// 
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
// 
// You should have received a copy of the GNU General Public License
// along with this program; if not, write to the Free Software
// Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA  02111-1307  USA
// 
// ****************************************************************************

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

using MeGUI.core.details;
using MeGUI.core.util;

namespace MeGUI
{
    /// <summary>
    /// Runs bsindex.exe (BestSource command line indexer), which writes the index of a track to the
    /// BestSource cache. The AviSynth+ plugin then finds it and opens the source without indexing.
    /// </summary>
    public class BestSourceIndexer : CommandlineJobProcessor<BestSourceIndexJob>
    {
        public static readonly JobProcessorFactory Factory =
                    new JobProcessorFactory(new ProcessorFactory(init), "BestSourceIndexer");

        private static IJobProcessor init(MainForm mf, Job j)
        {
            if (j is BestSourceIndexJob) return new BestSourceIndexer(GetExecutablePath());
            return null;
        }

        public BestSourceIndexer(string executableName)
        {
            UpdateCacher.CheckPackage("bestsource");
            Executable = executableName;
        }

        #region job processor
        public override void ProcessLine(string line, StreamType stream, ImageType oType)
        {
            Match m = Regex.Match(line, @"^Indexing: ([0-9]{1,3})(\.[0-9]+)?%", RegexOptions.Compiled);
            if (m.Success)
            {
                Su.PercentageCurrent = Int32.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                Su.Status = "Creating BestSource index...";
                return;
            }
            base.ProcessLine(line, stream, oType);
        }

        protected override string Commandline
        {
            get { return BuildArguments(Job.Input, Job.IsVideo, Job.Track, Job.DrcScale, false); }
        }

        protected override void checkJobIO()
        {
            base.checkJobIO();
            Su.Status = "Creating BestSource index...";
        }
        #endregion

        #region helpers used to create the jobs
        /// <summary>path of bsindex.exe, which is installed next to the BestSource plugin</summary>
        public static string GetExecutablePath()
        {
            string plugin = MainForm.Instance.Settings.BestSource.Path;
            if (String.IsNullOrEmpty(plugin))
                return String.Empty;
            return Path.Combine(Path.GetDirectoryName(plugin), "bsindex.exe");
        }

        /// <summary>true if bsindex.exe is available (older BestSource packages do not have it)</summary>
        public static bool IsAvailable()
        {
            string exe = GetExecutablePath();
            return !String.IsNullOrEmpty(exe) && File.Exists(exe);
        }

        private static string BuildArguments(string input, bool video, int track, double drcScale, bool check)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("--type " + (video ? "video" : "audio"));
            sb.Append(" --track " + track.ToString(CultureInfo.InvariantCulture));
            if (!video)
                sb.Append(" --drc " + drcScale.ToString(CultureInfo.InvariantCulture));
            if (check)
                sb.Append(" --check");
            sb.Append(" \"" + input + "\"");
            return sb.ToString();
        }

        /// <summary>
        /// true if bsindex.exe is available and says that this track has no valid index yet. When anything
        /// is unclear the answer is false: the plugin then simply indexes when the script is opened.
        /// </summary>
        public static bool NeedsIndex(string input, bool video, int track, double drcScale)
        {
            if (!IsAvailable() || String.IsNullOrEmpty(input) || !File.Exists(input))
                return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(GetExecutablePath(), BuildArguments(input, video, track, drcScale, true));
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.OutputDataReceived += delegate { };
                    p.ErrorDataReceived += delegate { };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(30000))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        return false;
                    }
                    return p.ExitCode == 3;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>the index job of a track, or null if bsindex.exe is missing or the index already exists</summary>
        public static BestSourceIndexJob CreateJobIfNeeded(string input, bool video, int track, double drcScale, bool loadSources)
        {
            if (!NeedsIndex(input, video, track, drcScale))
                return null;
            return new BestSourceIndexJob(input, video, track, drcScale, loadSources);
        }

        /// <summary>index job needed by the BSAudioSource call of an audio job, or null</summary>
        public static BestSourceIndexJob CreateJobForAudio(AudioJob job)
        {
            if (job == null || job.Settings == null || job.Settings.PreferredDecoder != AudioDecodingEngine.BestAudioSource
                || String.IsNullOrEmpty(job.Input) || Path.GetExtension(job.Input).ToLowerInvariant().Equals(".avs"))
                return null;
            return CreateJobIfNeeded(job.Input, false, job.BestSourceTrack, job.Settings.ApplyDRC ? 1 : 0, false);
        }

        private static readonly Regex bestSourceCall = new Regex(
            "BS(?<kind>Video|Audio)Source\\s*\\(\\s*\"(?<file>[^\"]+)\"(?<args>[^)]*)\\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>index jobs needed by the BSVideoSource / BSAudioSource calls of an AviSynth script (empty list if none)</summary>
        public static List<Job> CreateJobsForScript(string avsFile)
        {
            List<Job> jobs = new List<Job>();
            if (String.IsNullOrEmpty(avsFile) || !avsFile.ToLowerInvariant().EndsWith(".avs") || !File.Exists(avsFile) || !IsAvailable())
                return jobs;

            string script;
            try
            {
                script = File.ReadAllText(avsFile, Encoding.Default);
            }
            catch (Exception)
            {
                return jobs;
            }

            HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in bestSourceCall.Matches(script))
            {
                bool video = m.Groups["kind"].Value.Equals("Video", StringComparison.OrdinalIgnoreCase);
                string file = m.Groups["file"].Value;
                string args = m.Groups["args"].Value;

                int track = -1;
                Match t = Regex.Match(args, @"\btrack\s*=\s*(-?[0-9]+)", RegexOptions.IgnoreCase);
                if (t.Success)
                    Int32.TryParse(t.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out track);

                double drc = 0;
                Match d = Regex.Match(args, @"\bdrc_scale\s*=\s*(-?[0-9.]+)", RegexOptions.IgnoreCase);
                if (d.Success)
                    Double.TryParse(d.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out drc);

                if (!done.Add(file + "|" + video + "|" + track))
                    continue;
                BestSourceIndexJob job = CreateJobIfNeeded(file, video, track, drc, false);
                if (job != null)
                    jobs.Add(job);
            }
            return jobs;
        }
        #endregion
    }

    public class bestSourceIndexJobPostProcessor
    {
        public static JobPostProcessor PostProcessor = new JobPostProcessor(postprocess, "BestSource_postprocessor");
        private static LogItem postprocess(MainForm mainForm, Job ajob)
        {
            BestSourceIndexJob job = ajob as BestSourceIndexJob;
            if (job == null || !job.LoadSources || !job.IsVideo)
                return null;

            // the AVS Script Creator was waiting for the index: open it again, the script now loads instantly
            Util.ThreadSafeRun(mainForm, new MethodInvoker(
                delegate
                {
                    AviSynthWindow asw = new AviSynthWindow(mainForm, job.Input, job.Track, true);
                    asw.OpenScript += new OpenScriptCallback(mainForm.Video.openVideoFile);
                    asw.Show();
                }));
            return null;
        }
    }
}
