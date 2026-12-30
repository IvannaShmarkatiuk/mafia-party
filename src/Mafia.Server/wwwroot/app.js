import { roles, nightTexts, winnerTexts } from "./roles.js?v=2";
import { h, button, logo, message, phaseScreen, icon, showToast } from "./ui.js?v=2";
import { hostScreen } from "./host.js?v=2";

const screen = document.getElementById("screen");

let state = null;       // the last RoomView from the server
let deadline = 0;       // when the speech ends, in local time; 0 while the timer is not running
let stage = "";         // changes when the game moves on; resets the local choices below
let local = {};
let form = { page: "login", name: "", code: new URLSearchParams(location.search).get("room") ?? "" };

// Connection 

const connection = new signalR.HubConnectionBuilder().withUrl("/game")
  .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 2000 }) // never give up: phones get locked during the night
  .build();

connection.on("state", view => {
  if (state && state.code === view.code && view.version < state.version) return;
  state = view;
  deadline = view.timerRunning ? performance.now() + view.secondsLeft * 1000 : 0;
  const game = view.game ?? view.host;
  const next = game ? [game.phase, game.round, game.speakerId].join() : "lobby";
  if (next !== stage) { stage = next; local = {}; }
  render();
});
connection.onreconnected(resume);
connection.onreconnecting(() => showToast("Reconnecting..."));

async function call(method, ...args) {
  try {
    return { value: await connection.invoke(method, ...args) };
  } catch (error) {
    // SignalR puts the server's message after "HubException: ".
    return { error: error.message.split("HubException: ")[1] ?? "Something went wrong, try again" };
  }
}

async function send(method, ...args) {
  const result = await call(method, ...args);
  if (result.error) showToast(result.error);
  return result;
}

// The tab remembers its own seat (sessionStorage), so two tabs can be two players.
// The browser remembers the last seat too (localStorage): the login screen offers it if the tab was closed.
const readSeat = storage => { try { return JSON.parse(storage.getItem("seat")); } catch { return null; } };

function saveSeat(seat) {
  for (const storage of [sessionStorage, localStorage]) try { storage.setItem("seat", JSON.stringify(seat)); } catch { /* private mode */ }
}

async function resume() {
  const seat = readSeat(sessionStorage);
  if (!seat) return;
  const { error } = await call("Resume", seat.code, seat.token);
  if (!error) return;
  sessionStorage.removeItem("seat");
  state = null;
  render();
}

async function returnToGame(seat) {
  const { error } = await send("Resume", seat.code, seat.token);
  if (error) localStorage.removeItem("seat"); else saveSeat(seat);
  if (error) render();
}

// ---------- Small helpers ----------

const nameOf = id => state.seats.find(seat => seat.id === id).name;
const me = () => state.game.players.find(player => player.id === state.you);
function playerGrid(players, onpick, chosen) {
  return h("div", { className: "players" }, players.map(player => {
    const name = nameOf(player.id);
    return button(name, `pill${name.length > 8 ? " long" : ""}${player.id === chosen ? " chosen" : ""}`, () => onpick(player.id));
  }));
}

function set(changes) { Object.assign(local, changes); render(); }

// ---------- Screens before the game ----------

function loginScreen() {
  const name = h("input", { id: "name", className: "field", maxLength: 14, placeholder: "Alex", autocomplete: "off", value: form.name, oninput: () => form.name = name.value });
  const code = h("input", { id: "code", className: "field code", maxLength: 4, inputMode: "numeric", placeholder: "0000", autocomplete: "off", value: form.code, oninput: () => form.code = code.value });
  const enter = async event => {
    event.preventDefault();
    const { value } = await send("Join", form.code.trim(), form.name);
    if (value) saveSeat(value);
  };
  const last = readSeat(localStorage);
  return [
    h("div", { style: "height:63px" }), logo(),
    h("form", { onsubmit: enter, style: "display:contents" },
      h("label", { htmlFor: "name", style: "font-size:32px;margin-top:64px" }, "Enter your name"), name,
      h("label", { htmlFor: "code", style: "font-size:32px" }, "Room code"), code,
      h("button", { className: "primary", style: "margin-top:50px" }, "Enter")),
    h("div", { className: "push" }),
    last && button(`Return to room ${last.code}`, "link", () => returnToGame(last)),
    button("Create a room", "link", () => { form.page = "create"; render(); }),
  ];
}

const settings = { players: 10, sheriff: true, doctor: true, serialKiller: false, courtesan: true, fool: true, immortal: true };

function createScreen() {
  const toggle = (key, label) => h("label", { className: "row" }, h("span", {}, label),
    h("input", { type: "checkbox", className: "switch", checked: settings[key], onchange: event => settings[key] = event.target.checked }));
  const count = h("input", { type: "number", min: 4, max: 20, value: settings.players, ariaLabel: "Players", oninput: () => settings.players = count.valueAsNumber || 0 });
  const users = h("span", { ariaHidden: "true" });
  users.innerHTML = '<svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="#d0d0d0" stroke-width="1.5" stroke-linecap="round"><circle cx="12.2" cy="8.4" r="3.4"/><path d="M6.7 17.5c.6-2.500 2.800-4 5.500-4s4.900 1.500 5.500 4c.2.900-.6 1.900-1.600 1.900H8.300c-1 0-1.800-1-1.600-1.900ZM17.300 6.600a2.700 2.700 0 0 1 0 5.300M19.500 14.400c1.300.4 2.200 1.300 2.500 2.500.2.700-.4 1.200-1.100 1.200M6.700 6.600a2.700 2.700 0 0 0 0 5.300M4.500 14.400c-1.300.4-2.200 1.300-2.500 2.500-.2.700.4 1.200 1.100 1.200"/></svg>';
  const create = async () => {
    const { value } = await send("CreateRoom", settings);
    if (value) saveSeat(value);
  };
  return [
    logo(),
    h("div", { className: "settings" },
      h("h3", {}, "Players"), h("label", { className: "row" }, count, users),
      h("h3", {}, "Additional roles"),
      toggle("sheriff", "Sheriff"), toggle("doctor", "Doctor"), toggle("serialKiller", "Serial killer"),
      toggle("courtesan", "Courtesan"), toggle("fool", "Fool"), toggle("immortal", "Immortal")),
    button("Create a room", "primary", create),
    button("Back", "link", () => { form.page = "login"; render(); }),
  ];
}

function lobbyScreen() {
  return [
    h("div", { style: "align-self:flex-start;margin-left:-10px" }, logo()),
    h("dl", { className: "facts" },
      h("dt", {}, "Room code"), h("dd", {}, state.code),
      h("dt", {}, "Your name"), h("dd", {}, nameOf(state.you))),
    h("p", { className: "note", style: "margin-top:80px" }, "Wait for the host to start the game..."),
    h("ul", { className: "seats", style: "margin-top:40px" },
      state.seats.map(seat => h("li", { className: seat.isOnline ? "" : "offline" }, seat.name))),
  ];
}

// ---------- Screens of the game ----------

function roleCard(role, { open, onopen }) {
  const info = roles[role];
  const two = role === "Godfather" ? "two-lines" : "";
  const art = info.art[parseInt(state.you.slice(1)) % info.art.length];
  const front = local.showRules
    ? h("div", { className: "face rules" }, icon("return", "Back to the card", () => set({ showRules: false })),
        h("h2", { className: two }, info.name), h("p", {}, info.rules))
    : h("div", { className: "face" }, h("img", { src: `art/${art}.webp`, alt: "" }),
        h("h2", { className: two }, info.name), icon("info", "About this role", () => set({ showRules: true })));
  const sides = h("div", { className: `sides${open && local.wasOpen ? " turned" : ""}` },
    open ? h("div", { className: "side back" }) : button("", "side back", onopen, { ariaLabel: "Open your role" }),
    open && h("div", { className: "side front" }, front));
  if (open && !local.wasOpen) { // start closed, then turn, so that the flip is visible
    local.wasOpen = true;
    requestAnimationFrame(() => requestAnimationFrame(() => sides.classList.add("turned")));
  }
  return h("div", { className: "card" }, sides);
}

function revealScreen() {
  if (!local.begun) {
    local.beginTimer ??= setTimeout(() => set({ begun: true }), 1800);
    return [h("div", { className: "big", style: "font-size:64px;line-height:1.1;margin:auto" }, "Game begins!")];
  }
  return [
    h("h1", { style: "max-width:227px;margin-top:20px;min-height:104px" }, local.open ? "Your role is ..." : "Tap to open your role!"),
    roleCard(me().role, { open: local.open, onopen: () => set({ open: true }) }),
    local.open && !local.ready && button("Continue", "primary small push", () => { set({ ready: true }); send("Ready"); }),
    local.ready && h("p", { className: "note push" }, "Wait for the others..."),
  ];
}

function nightScreen() {
  const game = state.game;
  const role = me().role;
  const asleep = !me().isAlive || game.myActions.length === 0;
  if (asleep) return phaseScreen("Night", message(me().isAlive ? "Night falls, the city falls asleep" : "You're dead. You can watch the game unfold."),
    me().isAlive && h("p", { className: "note", style: "margin-top:40px" }, "Close your eyes until the host calls you"));

  const team = game.players.filter(player => player.id !== state.you && (player.role === "Mafia" || player.role === "Godfather"));
  if (game.round === 1 && team.length > 0 && !local.metTeam) {
    const name = role === "Godfather" ? "the godfather" : "a mafia";
    return phaseScreen("Night", message(`You are ${name}, meet the other mafias`),
      h("div", { className: "stack" }, team.map(player => h("div", { className: "big" }, nameOf(player.id))),
        button("Continue", "primary small", () => set({ metTeam: true }))));
  }

  if (local.error) return phaseScreen("Night", message(local.error),
    h("div", { className: "stack" }, button("Back", "primary small", () => set({ error: null, target: null }))));

  const earlierChecks = game.checks.filter(item => item.round !== game.round);
  const check = game.checks.find(item => item.round === game.round);
  if (check) return phaseScreen("Night", message(`${nameOf(check.targetId)} is`),
    h("div", { className: "stack" }, h("div", { className: "big" }, check.isMafia ? "Mafia" : "Not mafia"),
      h("p", { className: "note" }, "Remember it and close your eyes")), notebook(earlierChecks));

  if (game.hasActed && !local.changing) {
    const choices = Object.entries(game.mafiaChoices).filter(([id]) => id !== state.you);
    return phaseScreen("Night", message("Your choice is made. Close your eyes."),
      h("div", { className: "stack" }, teamChoices(choices),
        team.length > 0 && button("Change", "pill", () => set({ changing: true, target: null }))));
  }

  if (local.target) {
    const confirm = async () => {
      const kind = local.kind ?? game.myActions[0];
      const { error } = await call("Act", kind, local.target);
      set(error ? { error } : { changing: false, target: null });
    };
    return phaseScreen("Night", message(`You chose ${nameOf(local.target)}, continue?`),
      h("div", { className: "stack" }, button("Continue", "primary small", confirm),
        button("Back", "link", () => set({ target: null }))));
  }

  if (role === "Sheriff" && !local.kind) return phaseScreen("Night", message(nightTexts.Sheriff),
    h("div", { className: "stack" },
      button("Check the role", "pill", () => set({ kind: "Check" })),
      button("Kill", "pill", () => set({ kind: "Kill" }))), notebook(earlierChecks));

  const targets = game.players.filter(player => player.isAlive && !team.includes(player) && (player.id !== state.you || role === "Doctor"));
  const text = local.kind ? `Choose player you want to ${local.kind.toLowerCase()}` : nightTexts[role];
  return phaseScreen("Night", message(text), playerGrid(targets, target => set({ target })),
    teamChoices(Object.entries(game.mafiaChoices).filter(([id]) => id !== state.you)),
    local.kind && button("Back", "link", () => set({ kind: null })));
}

const teamChoices = choices => choices.length > 0 &&
  h("p", { className: "note", style: "margin-top:24px" }, choices.map(([id, target]) => h("span", { style: "display:block" }, `${nameOf(id)} chose ${nameOf(target)}`)));

function killedNames() {
  const killed = state.game.killedLastNight;
  if (killed.length === 0) return [message("No one died last night. The town is safe... for now.")];
  return [message("players who were killed out in the night"),
    h("div", { className: "stack" }, killed.map(id => h("div", { className: "big" }, nameOf(id))))];
}

function morningScreen() {
  return phaseScreen("Night", ...killedNames(),
    state.game.alibiId && !state.game.killedLastNight.includes(state.game.alibiId) &&
      h("p", { className: "note", style: "margin-top:40px" }, `${nameOf(state.game.alibiId)} has an alibi today`));
}

function discussionScreen() {
  const speaker = state.game.speakerId;
  const time = h("div", { className: "time", id: "countdown" });
  const waiting = !state.timerRunning;
  if (speaker === state.you) return phaseScreen("Day", message(waiting ? "You are next. Wait for the host to start your minute." : "It is your 1 minute! Speak!"),
    h("div", { className: "stack" }, time, !waiting && button("Finish", "primary small", () => send("EndSpeech"))));
  return phaseScreen("Day", message("Listen to other players. They have 1 minute to speak."),
    h("div", { className: "stack" }, h("div", { className: "big" }, nameOf(speaker)), time));
}

/** The sheriff's earlier results. Shown only at night, while the neighbours have their eyes closed. */
const notebook = checks => checks.length > 0 && h("p", { className: "note push" },
  checks.map(item => h("span", { style: "display:block" }, `${nameOf(item.targetId)}: ${item.isMafia ? "mafia" : "not mafia"}`)));

function votingScreen() {
  if (!me().isAlive) return phaseScreen("Day", message("You're dead. You can watch the game unfold."));
  const targets = state.game.players.filter(player => player.isAlive && player.id !== state.you && player.id !== state.game.alibiId);
  const vote = target => { set({ vote: target }); send("Vote", target); };
  return phaseScreen("Day", message("Choose the player you want to kick out in the vote"),
    playerGrid(targets, vote, local.vote),
    button("Skip", "link", () => vote(null), { style: "margin-top:16px" }),
    state.game.hasActed && h("p", { className: "note" }, "Your vote is in. You can still change it."));
}

function eveningScreen() {
  const out = state.game.votedOut;
  if (!out) return phaseScreen("Day", message("The vote is tied\nNo one is exiled today"));
  if (out === state.you) return phaseScreen("Day", message("You were voted out, now you're dead. You can watch the game unfold."));
  return phaseScreen("Day", message("player who was kicked out in the vote"),
    h("div", { className: "stack" }, h("div", { className: "big" }, nameOf(out))));
}

function finishedScreen() {
  const game = state.game;
  return [
    h("h1", { style: "font-size:48px;line-height:1.1;margin-top:40px" }, winnerTexts[game.winner]),
    h("p", { className: "note", style: "margin:20px 0 40px" }, game.winner === "None" ? "The host ended it early" : game.votedOut
      ? `${nameOf(game.votedOut)} was kicked out in the vote`
      : game.killedLastNight.length > 0 ? `Killed in the last night: ${game.killedLastNight.map(nameOf).join(", ")}` : ""),
    h("ul", { className: "results" }, game.players.map(player => h("li", { className: player.isAlive ? "" : "dead" },
      h("span", {}, nameOf(player.id)), h("span", {}, roles[player.role].name)))),
    h("p", { className: "note push" }, "The host can start a new game"),
  ];
}

const gameScreens = {
  RoleReveal: revealScreen, Night: nightScreen, Morning: morningScreen, Discussion: discussionScreen,
  Voting: votingScreen, Evening: eveningScreen, Finished: finishedScreen,
};

// ---------- Rendering ----------

function render() {
  const content = !state ? (form.page === "create" ? createScreen() : loginScreen())
    : state.you === null ? hostScreen(state, send)
    : !state.game ? lobbyScreen()
    : gameScreens[state.game.phase]();
  screen.replaceChildren(...content.filter(Boolean));
  showTime();
}

function showTime() {
  const element = document.getElementById("countdown");
  if (!element) return;
  const seconds = deadline ? Math.max(0, Math.ceil((deadline - performance.now()) / 1000)) : 60;
  element.textContent = `${String(Math.floor(seconds / 60)).padStart(2, "0")}:${String(seconds % 60).padStart(2, "0")}`;
}
setInterval(showTime, 250);

render();
connection.start().then(resume, () => showToast("Cannot reach the server. Reload the page to try again."));
