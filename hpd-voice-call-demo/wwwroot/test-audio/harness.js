// Test harness for scripted calls: a fake microphone that plays recorded caller lines, and WebRTC receive stats.
// Loaded only when a test injects it; the page never loads it. Results are mirrored to <pre id="t-out">.
(() => {
  const T = window.T = { pcs: [], buffers: {}, stats: [] };
  const out = document.createElement('pre');
  out.id = 't-out';
  out.style.display = 'none';
  document.body.appendChild(out);
  const publish = (value) => { out.textContent = JSON.stringify(value); };

  const Native = window.RTCPeerConnection;
  window.RTCPeerConnection = function (...args) { const p = new Native(...args); T.pcs.push(p); return p; };
  window.RTCPeerConnection.prototype = Native.prototype;

  navigator.mediaDevices.getUserMedia = async () => {
    T.ctx = new AudioContext({ sampleRate: 48000 });
    await T.ctx.resume();
    T.dest = T.ctx.createMediaStreamDestination();
    for (const k of ['a', 'b', 'c', 'd', 'e', 'n']) {
      const r = await fetch(`/test-audio/${k}.wav`);
      T.buffers[k] = await T.ctx.decodeAudioData(await r.arrayBuffer());
    }
    // A real mic never goes silent to the bit: keep a -66 dBFS noise bed playing so Chrome keeps sending frames.
    const bed = T.ctx.createBuffer(1, T.ctx.sampleRate * 2, T.ctx.sampleRate);
    const data = bed.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = (Math.random() * 2 - 1) * 0.0005;
    const src = T.ctx.createBufferSource();
    src.buffer = bed; src.loop = true; src.connect(T.dest); src.start();
    return T.dest.stream;
  };

  T.say = (k) => { const s = T.ctx.createBufferSource(); s.buffer = T.buffers[k]; s.connect(T.dest); s.start(); };

  T.sample = async () => {
    const p = T.pcs[T.pcs.length - 1];
    if (!p || p.connectionState === 'closed') return;
    const r = await p.getStats();
    let a = null;
    let sent = 0;
    r.forEach((s) => { if (s.type === 'inbound-rtp' && s.kind === 'audio') a = s; if (s.type === 'outbound-rtp' && s.kind === 'audio') sent = s.packetsSent; });
    if (!a) return;
    T.sent = sent;
    T.stats.push({
      t: Date.now(), recv: a.totalSamplesReceived, concealed: a.concealedSamples, silent: a.silentConcealedSamples,
      events: a.concealmentEvents, lost: a.packetsLost, jbDelay: a.jitterBufferDelay, jbEmitted: a.jitterBufferEmittedCount,
      stretched: a.insertedSamplesForDeceleration, squeezed: a.removedSamplesForAcceleration, jitter: a.jitter, energy: a.totalAudioEnergy, received: a.packetsReceived,
    });
  };

  T.summary = () => {
    const s = T.stats.filter((x) => x.recv > 0);
    if (s.length < 2) return { stats: 'none', pcs: T.pcs.length, mic: !!T.ctx };
    const l = s[s.length - 1];
    return {
      pcs: T.pcs.length, mic: !!T.ctx, sent: T.sent, seconds: (l.t - s[0].t) / 1000, receivedMs: Math.round(l.recv / 48),
      concealedNonSilentMs: Math.round((l.concealed - l.silent) / 48), concealedSilentMs: Math.round(l.silent / 48),
      concealmentEvents: l.events, packetsLost: l.lost,
      avgJitterBufferMs: +(1000 * l.jbDelay / Math.max(1, l.jbEmitted)).toFixed(1),
      stretchedMs: Math.round((l.stretched || 0) / 48), squeezedMs: Math.round((l.squeezed || 0) / 48),
    };
  };

  setInterval(async () => { await T.sample(); publish(T.summary()); }, 1000);
  // Commands from outside the page: set data-cmd on #t-out ("say:a", "reset", "dump").
  new MutationObserver(() => {
    const cmd = out.dataset.cmd;
    if (!cmd) return;
    delete out.dataset.cmd;
    if (cmd.startsWith('say:')) T.say(cmd.slice(4));
    if (cmd === 'reset') { T.stats = []; T.pcs = []; }
    if (cmd === 'dump') {
      // Seconds where audio was concealed while the far end was not silent, and how much (ms).
      const rows = [];
      for (let i = 1; i < T.stats.length; i++) {
        const a = T.stats[i - 1], b = T.stats[i];
        const ms = Math.round(((b.concealed - b.silent) - (a.concealed - a.silent)) / 48);
        const stretch = Math.round(((b.stretched || 0) - (a.stretched || 0)) / 48);
        if (ms > 0 || stretch > 0) rows.push([Math.round((b.t - T.stats[0].t) / 1000), ms, stretch, b.events - a.events]);
      }
      out.dataset.rows = JSON.stringify(rows);
      // Per second while the agent is audible: packets received and RFC 3550 arrival jitter (ms).
      const speech = [];
      for (let i = 1; i < T.stats.length; i++) {
        const a = T.stats[i - 1], b = T.stats[i];
        if ((b.energy - a.energy) > 0.001) speech.push([Math.round((b.t - T.stats[0].t) / 1000), b.received - a.received, +(1000 * b.jitter).toFixed(1)]);
      }
      out.dataset.speech = JSON.stringify(speech);
    }
  }).observe(out, { attributes: true });
  publish({ installed: true });
})();
