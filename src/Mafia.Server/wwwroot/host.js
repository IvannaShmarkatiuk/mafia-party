// The host's screen: all roles, everything that happens at night, and the controls of the game.
import { roles, winnerTexts } from "./roles.js?v=2";
import { h, button, logo, showToast } from "./ui.js?v=2";

const verbs = { Kill: "kills", Check: "checks", Heal: "heals", Block: "visits" };
const outcomes = {
  Killed: "killed", SavedByDoctor: "saved by the doctor", SavedByCourtesan: "saved by the courtesan", Immortal: "immortal, survives", Blocked: "blocked by the courtesan",
  Overruled: "not the mafia's choice", IsMafia: "mafia", NotMafia: "not mafia", Done: "",
};

export function hostScreen(state, send) {
  const game = state.host;
  const name = id => state.seats.find(seat => seat.id === id).name;
  return game ? gamePanel(state, game, name, send) : lobby(state, send);
}

function lobby(state, send) {
  const free = state.settings.players - state.seats.length;
  const link = `${location.origin}/?room=${state.code}`;
  const share = async () => {
    try {
      if (navigator.share) await navigator.share({ title: "Mafia", url: link });
      else { await navigator.clipboard.writeText(link); showToast("Link copied"); }
    } catch (error) {
      if (error.name !== "AbortError") showToast(link); // no clipboard access: show the link itself
    }
  };
  return [
    logo(),
    h("p", { className: "note", style: "margin-top:28px" }, "Room code"),
    h("div", { className: "big" }, state.code),
    button("Share the link", "pill", share, { style: "margin-top:16px" }),
    h("p", { className: "note", style: "margin:40px 0 16px" }, `Players ${state.seats.length} / ${state.settings.players}`),
    h("ul", { className: "seats" }, state.seats.map(seat => h("li", { className: seat.isOnline ? "" : "offline" }, seat.name,
      button("×", "remove", () => send("Remove", seat.id), { ariaLabel: `Remove ${seat.name}` })))),
    h("div", { className: "stack push" },
      free > 0 && button(free === 1 ? "Add 1 bot" : `Add ${free} bots`, "pill", () => send("FillWithBots")),
      button("Start the game", "primary", () => send("Start"), { disabled: state.seats.length < 4 })),
  ];
}

function gamePanel(state, game, name, send) {
  const next = text => button(text, "primary small", () => send("Next", game.phase, game.speakerId ?? game.awakeRole));
  const names = ids => ids.map(name).join(", ");
  const waiting = game.waitingFor.length > 0 && `Waiting for ${names(game.waitingFor)}`;

  const steps = {
    RoleReveal: () => ["Roles", "Players are opening their cards", next("Start the night")],
    Night: () => nightSteps(game, name, next),
    Morning: () => [`Morning ${game.round}`, game.killedLastNight.length ? `Killed: ${names(game.killedLastNight)}` : "No one died last night", next("Start the day")],
    Discussion: () => [`Day ${game.round}`, h("span", { className: "speaker" }, name(game.speakerId)),
      h("div", { className: "time", id: "countdown" }),
      state.timerRunning ? next("Next player") : button("Start 1 minute", "primary small", () => send("StartSpeech")),
      !state.timerRunning && button("Skip", "link", () => send("Next", game.phase, game.speakerId))],
    Voting: () => [`Voting ${game.round}`, waiting, next("End the vote")],
    Evening: () => [`Evening ${game.round}`, game.votedOut ? `Kicked out: ${name(game.votedOut)}` : "The vote is tied, no one is exiled", next("Start the night")],
    Finished: () => [winnerTexts[game.winner], game.winner === "None" ? "You ended it early" : game.votedOut ? `Kicked out: ${name(game.votedOut)}`
      : game.killedLastNight.length > 0 && `Killed: ${names(game.killedLastNight)}`, button("Play again", "primary small", () => send("PlayAgain"))],
  };
  const [title, note, ...controls] = steps[game.phase]();

  return [
    h("section", { className: "control" }, h("h1", {}, title), note && h("p", { className: "note" }, note), ...controls),
    h("ul", { className: "results" }, game.players.map(player => {
      const seat = state.seats.find(item => item.id === player.id);
      return h("li", { className: `${player.isAlive ? "" : "dead"} ${isActive(game, player) ? "speaking" : ""}` },
        h("span", {}, seat.name, !seat.isOnline && h("small", {}, " offline"), h("small", { className: "now" }, activity(game, player.id, name))),
        h("span", {}, roles[player.role].name));
    })),
    history(game, name),
    game.phase !== "Finished" && button("End the game", "link push", () => {
      if (confirm("End the game for everyone? All roles will be revealed.")) send("StopGame");
    }),
  ];
}

const isActive = (game, player) => player.id === game.speakerId || (player.isAlive && game.awakeRole !== null
  && (player.role === game.awakeRole || (game.awakeRole === "Mafia" && player.role === "Godfather")));

const callNames = { Mafia: "Mafia", Sheriff: "Sheriff", Courtesan: "Courtesan", Doctor: "Doctor", SerialKiller: "Serial killer" };

/** The host's script for the night: whom to wake up now and who is next. */
function nightSteps(game, name, next) {
  const role = game.awakeRole;
  const awake = game.players.filter(player => player.isAlive && (player.role === role || (role === "Mafia" && player.role === "Godfather")));
  const following = game.wakeOrder[game.wakeOrder.indexOf(role) + 1];
  const note = awake.length === 0 ? "This role is out of the game. Call it anyway and wait a little, so that nobody finds out"
    : game.waitingFor.length > 0 ? `Waiting for ${game.waitingFor.map(name).join(", ")}`
    : `Done. Say: "${callNames[role]}, fall asleep"`;
  return [`Night ${game.round}`,
    h("span", { className: "speaker" }, `"${callNames[role]}, wake up"`),
    h("p", { className: "note" }, note),
    next(following ? `Next: ${callNames[following]}` : "End the night")];
}

/** What the player has chosen in the current night or vote. */
function activity(game, id, name) {
  const action = game.nightActions[id];
  if (action) return `${verbs[action.kind]} ${name(action.targetId)}`;
  if (id in game.votes) return game.votes[id] ? `votes for ${name(game.votes[id])}` : "skips the vote";
  return "";
}

function history(game, name) {
  const rounds = [...new Set([...game.nights, ...game.days].map(item => item.round))].sort((a, b) => b - a);
  if (rounds.length === 0) return null;
  return h("section", { className: "history" }, h("h2", {}, "History"), rounds.flatMap(round => {
    const day = game.days.find(item => item.round === round);
    return [
      day && h("p", {}, h("b", {}, `Day ${round}: `), day.votedOut ? `${name(day.votedOut)} is kicked out` : "no one is exiled"),
      h("p", {}, h("b", {}, `Night ${round}`)),
      ...game.nights.filter(item => item.round === round).map(event => h("p", {},
        `${name(event.actorId)} ${verbs[event.kind]} ${name(event.targetId)}${outcomes[event.outcome] ? ` - ${outcomes[event.outcome]}` : ""}`)),
    ];
  }));
}
