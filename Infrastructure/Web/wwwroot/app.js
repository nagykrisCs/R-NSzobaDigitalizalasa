// Mérőszobatérkép – kliensoldal (külső könyvtár nélkül).
// Az adatokat REFRESH másodpercenként kéri le, a hátralévő időt másodpercenként helyben számolja.
"use strict";

// TV-nézet: http://…:5080/?tv  (teljes képernyő, görgetés nélkül, eseménytábla nélkül)
const TV_MODE = new URLSearchParams(location.search).has("tv");
const TV_RELOAD_HOURS = 6;   // időnkénti teljes újratöltés: programfrissítés után is az új felület fut a TV-n

let refreshSeconds = 5;
let snapshot = null;
let clockOffsetMs = 0;  // szerveridő − kliensidő (hogy a visszaszámlálás a szerver órájához igazodjon)

const $ = (id) => document.getElementById(id);

// ---------------------------------------------------------------- segédfüggvények

/** "2026-12-01T10:33:41.1234567" → helyi Date (a szerver helyi időt küld, időzóna nélkül). */
function parseLocal(text) {
  if (!text) return null;
  const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.(\d{1,3}))?/.exec(text);
  if (!m) return null;
  return new Date(+m[1], +m[2] - 1, +m[3], +m[4], +m[5], +m[6], m[7] ? +m[7].padEnd(3, "0") : 0);
}

const serverNow = () => new Date(Date.now() + clockOffsetMs);

/** másodperc → "7:05" / "1:02:09" (előjel nélkül) */
function formatDuration(seconds) {
  const s = Math.max(0, Math.round(Math.abs(seconds)));
  const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), sec = s % 60;
  const pad = (n) => String(n).padStart(2, "0");
  return h > 0 ? `${h}:${pad(m)}:${pad(sec)}` : `${m}:${pad(sec)}`;
}

const formatTime = (date) => date ? date.toLocaleTimeString("hu-HU", { hour: "2-digit", minute: "2-digit", second: "2-digit" }) : "–";
const formatShortTime = (date) => date ? date.toLocaleTimeString("hu-HU", { hour: "2-digit", minute: "2-digit" }) : "–";

function escapeHtml(value) {
  return String(value ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
}

/** Hosszú DMC rövidítése: eleje…vége (a teljes érték a title-ben). */
function shortDmc(dmc) {
  return dmc.length > 22 ? `${dmc.slice(0, 10)}…${dmc.slice(-8)}` : dmc;
}

const STATE = {
  Measuring: { css: "measuring", label: "Mérés" },
  Overdue: { css: "overdue", label: "Túllépés" },
  Idle: { css: "idle", label: "Szabad" },
  Unknown: { css: "unknown", label: "Ismeretlen" },
};

// ---------------------------------------------------------------- kártyák

function machineCard(machine) {
  const state = STATE[machine.state] ?? STATE.Unknown;
  const style = `grid-column:${machine.column};grid-row:${machine.row}`;
  const head = `
    <div class="machine-head">
      <div>
        <h3 class="machine-name">${escapeHtml(machine.name)}</h3>
        <div class="machine-id">${escapeHtml(machine.machineId)}</div>
        ${machine.isConfigured ? "" : `<div class="machine-unconfigured">nincs a térkép-beállításban</div>`}
      </div>
      <span class="state-pill">${state.label}</span>
    </div>`;

  return `<article class="machine ${state.css}" style="${style}" data-machine="${escapeHtml(machine.machineId)}">
    ${head}
    ${machine.current ? currentBody(machine) : idleBody(machine)}
  </article>`;
}

function currentBody(machine) {
  const c = machine.current;
  const e = c.estimate;
  const started = parseLocal(c.startedAt);
  const expectedFinish = parseLocal(c.expectedFinishAt);

  const estimateNote = e
    ? `Becslés: ${escapeHtml(e.sourceName)} · ${escapeHtml(e.basis)} · ${e.usedSampleCount} mérés átlaga` +
      (e.sampleCount > e.usedSampleCount ? ` (${e.sampleCount - e.usedSampleCount} kiugró kihagyva)` : "")
    : "Nincs becslés: erre az alkatrészre még nincs elég ciklusidő-adat (gyűjtés folyamatban).";

  const big = machine.state === "Unknown"
    ? `<div class="big" data-elapsed>–</div><div class="big-label">óta nyitott – a ZARAS valószínűleg elveszett</div>`
    : e
      ? `<div class="big" data-remaining>–</div><div class="big-label" data-remaining-label>hátralévő idő · várható vége ${formatShortTime(expectedFinish)}</div>
         <div class="progress" aria-hidden="true"><span data-progress></span></div>`
      : `<div class="big" data-elapsed>–</div><div class="big-label">eltelt idő (nincs becslés)</div>`;

  return `
    <div>${big}</div>
    <dl class="facts">
      <dt>DMC</dt><dd class="mono" title="${escapeHtml(c.dmcId)}">${escapeHtml(shortDmc(c.dmcId))}</dd>
      <dt>Alkatrész</dt><dd class="mono">${escapeHtml(c.partKey)}</dd>
      <dt>Kezdés</dt><dd>${formatTime(started)} · ${escapeHtml(c.uniqueId)}</dd>
      ${e ? `<dt>Eltelt</dt><dd><span data-elapsed-small>–</span> / várható ${formatDuration(e.expectedSeconds)}</dd>` : ""}
    </dl>
    <div class="estimate-note ${e ? "" : "none"}">${estimateNote}</div>`;
}

function idleBody(machine) {
  const last = machine.last;
  const lastText = last
    ? `<dl class="facts">
         <dt>Utolsó</dt><dd class="mono" title="${escapeHtml(last.dmcId)}">${escapeHtml(shortDmc(last.dmcId))}</dd>
         <dt>Végzett</dt><dd>${formatTime(parseLocal(last.finishedAt))}${last.cycleSeconds ? ` · ciklus ${formatDuration(last.cycleSeconds)}` : ""}</dd>
       </dl>`
    : `<p class="muted">Nincs friss mérés ezen a gépen.</p>`;
  return `<div class="idle-text">Szabad</div>${lastText}`;
}

/** Másodpercenként: eltelt / hátralévő idő és folyamatjelző frissítése a DOM újraépítése nélkül. */
function tick() {
  $("clock").textContent = formatTime(new Date());
  if (!snapshot) return;
  const now = serverNow();

  for (const machine of snapshot.machines) {
    const card = document.querySelector(`[data-machine="${CSS.escape(machine.machineId)}"]`);
    if (!card || !machine.current) continue;

    const c = machine.current;
    const elapsed = (now - parseLocal(c.startedAt)) / 1000;
    card.querySelectorAll("[data-elapsed], [data-elapsed-small]").forEach((el) => (el.textContent = formatDuration(elapsed)));

    if (c.estimate && machine.state !== "Unknown") {
      const remaining = c.estimate.expectedSeconds - elapsed;
      const big = card.querySelector("[data-remaining]");
      if (big) big.textContent = remaining >= 0 ? formatDuration(remaining) : `+${formatDuration(remaining)}`;
      const label = card.querySelector("[data-remaining-label]");
      if (label && remaining < 0) label.textContent = `túllépés a várható ${formatDuration(c.estimate.expectedSeconds)}-hoz képest`;
      const bar = card.querySelector("[data-progress]");
      if (bar) bar.style.width = `${Math.min(100, Math.max(0, (elapsed / c.estimate.expectedSeconds) * 100)).toFixed(1)}%`;
    }
  }
  updateNextFinish(now);
}

function updateNextFinish(now) {
  const candidates = snapshot.machines
    .filter((m) => m.current?.estimate && m.state === "Measuring")
    .map((m) => ({ m, remaining: m.current.estimate.expectedSeconds - (now - parseLocal(m.current.startedAt)) / 1000 }))
    .filter((x) => x.remaining >= 0)
    .sort((a, b) => a.remaining - b.remaining);

  $("next-finish").textContent = candidates.length
    ? `${candidates[0].m.name} – kb. ${formatDuration(candidates[0].remaining)} múlva`
    : "–";
}

// ---------------------------------------------------------------- adatlekérés

async function getJson(url) {
  const response = await fetch(url, { cache: "no-store" });
  if (!response.ok) throw new Error(`${url}: HTTP ${response.status}`);
  return response.json();
}

async function refreshRoom() {
  try {
    const received = Date.now();
    snapshot = await getJson("/api/room");
    clockOffsetMs = parseLocal(snapshot.generatedAt) - received;

    $("room-title").textContent = snapshot.title;
    document.title = `${snapshot.title} – Mérőszobatérkép`;
    $("updated").textContent = `frissítve ${formatTime(parseLocal(snapshot.generatedAt))}`;

    const columns = Math.max(1, ...snapshot.machines.map((m) => m.column));
    const rows = Math.max(1, ...snapshot.machines.map((m) => m.row));
    const room = $("room");
    room.style.setProperty("--columns", columns);
    room.style.setProperty("--rows", rows);
    room.innerHTML = snapshot.machines.map(machineCard).join("");

    const count = (state) => snapshot.machines.filter((m) => m.state === state).length;
    $("count-measuring").textContent = count("Measuring") + count("Overdue");
    $("count-idle").textContent = count("Idle");
    $("count-overdue").textContent = count("Overdue");
    $("count-unknown").textContent = count("Unknown");

    $("error").hidden = true;
    tick();
  } catch (err) {
    $("error").hidden = false;
    $("error").textContent = `Az adatok nem frissíthetők (${err.message}). Az utolsó ismert állapot látható.`;
  }
}

const OUTCOME = {
  NewMeasurementStarted: ["új mérés", ""],
  EndMatchedToStart: ["lezárva", ""],
  StartMatchedToEarlierEnd: ["sorrenden kívül párosítva", "outcome-warn"],
  OrphanEndRecorded: ["ZARAS START nélkül", "outcome-warn"],
  Duplicate: ["duplikátum", "muted"],
  Rejected: ["elutasítva", "outcome-bad"],
};

async function refreshEvents() {
  try {
    const events = await getJson("/api/events?count=15");
    $("events-body").innerHTML = events.length
      ? events.map((e) => {
          const [text, css] = OUTCOME[e.outcome] ?? [e.outcome, ""];
          const uid = e.measurementId ? `UID-${String(e.measurementId).padStart(4, "0")}` : "–";
          return `<tr>
            <td>${formatTime(parseLocal(e.eventTime))}${e.isDateUncertain ? " ?" : ""}</td>
            <td>${e.eventType === "Start" ? "START" : "ZARAS"}</td>
            <td class="mono">${escapeHtml(e.machineId)}</td>
            <td class="mono" title="${escapeHtml(e.dmcId)}">${escapeHtml(shortDmc(e.dmcId))}</td>
            <td class="${css}">${text}</td>
            <td class="mono">${uid}</td>
          </tr>`;
        }).join("")
      : `<tr><td colspan="6" class="muted">Még nincs beérkezett esemény.</td></tr>`;
  } catch {
    /* a hibát a térkép-frissítés már jelzi */
  }
}

async function refreshStatus() {
  try {
    const status = await getJson("/api/status");
    refreshSeconds = status.refreshSeconds || refreshSeconds;
    $("demo-badge").hidden = !status.demoMode;

    const badge = $("monitor-status");
    if (!status.monitorEnabled) {
      badge.className = "badge";
      badge.textContent = "Figyelő kikapcsolva";
    } else {
      const available = status.sources.filter((s) => s.available).length;
      const ok = available === status.sources.length;
      badge.className = `badge ${ok ? "ok" : "warn"}`;
      badge.textContent = `Figyelő: ${available}/${status.sources.length} mappa elérhető`;
      badge.title = status.sources.map((s) => `${s.available ? "✓" : "✗"} ${s.watchDirectory}`).join("\n");
    }
  } catch {
    $("monitor-status").className = "badge warn";
    $("monitor-status").textContent = "Szerver nem elérhető";
  }
}

async function loop() {
  await Promise.all([refreshRoom(), TV_MODE ? Promise.resolve() : refreshEvents()]);
  setTimeout(loop, refreshSeconds * 1000);
}

if (TV_MODE) {
  document.body.classList.add("tv");
  setTimeout(() => location.reload(), TV_RELOAD_HOURS * 3600 * 1000);
}

refreshStatus().then(loop);
setInterval(refreshStatus, 15000);
setInterval(tick, 1000);
