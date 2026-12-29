using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Infrastructure;
using Flow.Launcher.Plugin;
using Meziantou.Framework.Win32;
using Nerdbank.Streams;

#nullable enable

namespace Flow.Launcher.Core.Plugin
{
    internal abstract class ProcessStreamPluginV2 : JsonRPCPluginV2
    {
        private static readonly JobObject _jobObject = new();

        static ProcessStreamPluginV2()
        {
            _jobObject.SetLimits(new JobObjectLimits()
            {
                Flags = JobObjectLimitFlags.KillOnJobClose | JobObjectLimitFlags.DieOnUnhandledException |
                        JobObjectLimitFlags.SilentBreakawayOk
            });

            _jobObject.AssignProcess(Process.GetCurrentProcess());
        }

        protected sealed override IDuplexPipe ClientPipe { get; set; } = null!;

        protected abstract ProcessStartInfo StartInfo { get; set; }

        protected Process ClientProcess { get; set; } = null!;

        public override async Task InitAsync(PluginInitContext context)
        {
            StartInfo.EnvironmentVariables["FLOW_VERSION"] = Constant.Version;
            StartInfo.EnvironmentVariables["FLOW_PROGRAM_DIRECTORY"] = Constant.ProgramDirectory;
            StartInfo.EnvironmentVariables["FLOW_APPLICATION_DIRECTORY"] = Constant.ApplicationDirectory;

            StartInfo.RedirectStandardError = true;
            StartInfo.RedirectStandardInput = true;
            StartInfo.RedirectStandardOutput = true;
            StartInfo.CreateNoWindow = true;
            StartInfo.UseShellExecute = false;
            StartInfo.WorkingDirectory = context.CurrentPluginMetadata.PluginDirectory;

            var process = Process.Start(StartInfo);
            ArgumentNullException.ThrowIfNull(process);
            ClientProcess = process;
            _jobObject.AssignProcess(ClientProcess);

            SetupPipe(ClientProcess);

            ErrorStream = ClientProcess.StandardError;

            await base.InitAsync(context);
        }

        private void SetupPipe(Process process)
        {
            var reader = CreatePipeReader(process.StandardOutput.BaseStream);
            var writer = PipeWriter.Create(process.StandardInput.BaseStream);
            ClientPipe = new DuplexPipe(reader, writer);
        }

        internal static PipeReader CreatePipeReader(Stream source)
        {
            var pipe = new Pipe();
            var thread = new Thread(() => CopyToPipe(source, pipe.Writer))
            {
                IsBackground = true,
                Name = "Flow.Launcher V2 plugin output reader"
            };
            thread.Start();
            return pipe.Reader;
        }

        private static void CopyToPipe(Stream source, PipeWriter writer)
        {
            var buffer = new byte[4096];
            try
            {
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    var destination = writer.GetSpan(read);
                    buffer.AsSpan(0, read).CopyTo(destination);
                    writer.Advance(read);
#pragma warning disable VSTHRD002 // Dedicated reader thread; blocking prevents unbounded pipe growth.
                    writer.FlushAsync().GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
                }

                writer.Complete();
            }
            catch (Exception e)
            {
                writer.Complete(e);
            }
        }

        public override async Task ReloadDataAsync()
        {
            var oldProcess = ClientProcess;
            ClientProcess = Process.Start(StartInfo)!;
            ArgumentNullException.ThrowIfNull(ClientProcess);
            SetupPipe(ClientProcess);
            await base.ReloadDataAsync();
            oldProcess.Kill(true);
            await oldProcess.WaitForExitAsync();
            oldProcess.Dispose();
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            ClientProcess.Kill(true);
            await ClientProcess.WaitForExitAsync();
            ClientProcess.Dispose();
        }
    }
}
