// Desenha sprites e blocos das listas em segundo plano, para a janela não travar.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Sma2Editor
{
    public sealed class ArtWorker : IDisposable
    {
        readonly ConcurrentDictionary<string, SpriteImage> done = new ConcurrentDictionary<string, SpriteImage>();
        readonly Stack<KeyValuePair<string, Func<LevelRenderer, SpriteRenderer, SpriteImage>>> jobs = new Stack<KeyValuePair<string, Func<LevelRenderer, SpriteRenderer, SpriteImage>>>();
        readonly HashSet<string> asked = new HashSet<string>();
        readonly Action ready;
        volatile bool stop;

        /// ready é chamado na thread de trabalho a cada desenho pronto.
        public ArtWorker(RomFile rom, Action ready)
        {
            this.ready = ready; var copy = new RomFile((byte[])rom.Data.Clone());
            new Thread(() => Work(copy)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "desenhos" }.Start();
        }

        public bool Busy { get { lock (jobs) return asked.Count > done.Count; } }

        /// false = ainda não está pronto (o pedido fica na fila; os mais novos vêm primeiro). img null = não tem desenho.
        public bool Get(string key, Func<LevelRenderer, SpriteRenderer, SpriteImage> make, out SpriteImage img)
        {
            if (done.TryGetValue(key, out img)) return true;
            lock (jobs) if (asked.Add(key)) { jobs.Push(new KeyValuePair<string, Func<LevelRenderer, SpriteRenderer, SpriteImage>>(key, make)); Monitor.Pulse(jobs); }
            return false;
        }

        void Work(RomFile rom)
        {
            LevelRenderer levels; try { levels = new LevelRenderer(rom); } catch (Exception) { return; }     // sem desenhos, as listas mostram só os nomes
            var sprites = new SpriteRenderer(levels);
            while (true)
            {
                KeyValuePair<string, Func<LevelRenderer, SpriteRenderer, SpriteImage>> job;
                lock (jobs) { while (jobs.Count == 0 && !stop) Monitor.Wait(jobs); if (stop) return; job = jobs.Pop(); }
                SpriteImage img = null;
                try { img = job.Value(levels, sprites); } catch (Exception) { }     // um item que trava o jogo só fica sem desenho
                done[job.Key] = img; ready();
            }
        }
        public void Dispose() { stop = true; lock (jobs) Monitor.PulseAll(jobs); }
    }
}
