// Read-only historical diagnostic. Requires Node 22 and NseMcpApi on loopback.
import assert from 'node:assert/strict';

async function read(path) {
  const response = await fetch('http://127.0.0.1:5193/api/' + path);
  if (!response.ok) throw new Error('API status ' + response.status);
  return response.json();
}

function series(day, time) {
  return read('prediction/bel/early-warning?asOfUtc=' + day + 'T' + time + 'Z');
}

const stats = {
  sessions: 0, observations: 0, eligible: 0, paired: 0, combined: 0,
  fall: { outcomes: 0, alerts: 0, hits: 0 },
  rise: { outcomes: 0, alerts: 0, hits: 0 }
};

for (let day = Date.parse('2026-11-19'); day <= Date.parse('2026-12-24'); day += 86400000) {
  const date = new Date(day).toISOString().slice(0, 10);
  if ([0, 6].includes(new Date(day).getUTCDay())) continue;
  const warnings = await series(date, '10:00:00');
  if (!warnings.length) continue;
  if (date === '2026-12-24') {
    const earlier = await series(date, '08:30:00');
    assert.deepEqual(earlier, warnings.filter(w => Date.parse(w.completedUtc) <= Date.parse(date+'T08:30:00Z')));
  }
  const bars = await read('market/candles?symbol=BEL&interval=OneMinute&fromUtc=' + date +
    'T03:45:00Z&toUtc=' + date + 'T09:59:00Z');
  const prices = new Map(bars.filter(b => b.isFinal && b.dataQuality === 4 && b.volume != null)
    .map(b => [Date.parse(b.startUtc), b.close]));
  stats.sessions++;
  for (const w of warnings) {
    stats.observations++;
    if (w.combinedSignal !== 'UNAVAILABLE') stats.paired++;
    if (w.combinedSignal === 'SUDDEN_FALL_RISK') stats.combined++;
    // Future prices are observed here only, after the service has generated the warning.
    const next = [1, 2, 3].map(n => prices.get(Date.parse(w.timestampUtc) + n * 60000));
    if (!next.every(Number.isFinite)) continue;
    stats.eligible++;
    for (const side of ['fall', 'rise']) {
      const outcome = side === 'fall' ? next[2] <= w.price * .997 : next[2] >= w.price * 1.003;
      const alert = w[side + 'Score'] >= 5;
      if (outcome) stats[side].outcomes++;
      if (alert) stats[side].alerts++;
      if (alert && outcome) stats[side].hits++;
    }
  }
}
console.log(JSON.stringify(stats));
