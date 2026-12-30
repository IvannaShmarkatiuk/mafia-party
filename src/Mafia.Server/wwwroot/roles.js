// Names, art and rule texts of the role cards, as in the Figma file.
export const roles = {
  Townsfolk: { name: "Townsfolk", art: ["townsfolk1", "townsfolk2"], rules: "You are a regular citizen with no special powers. Your goal is to identify and lynch the hidden Mafia members during the day by using logic, observing behavior, and communicating with other players. You must work together to survive and protect the village before the Mafia eliminates everyone." },
  Mafia: { name: "Mafia", art: ["mafia"], rules: "You are the hidden threat. Your goal is to eliminate all Townsfolk. Wake up at night with your accomplices to secretly murder one player. During the day, lie, blend in, and manipulate the vote to frame innocent players and avoid execution." },
  Godfather: { name: "The Godfather", art: ["godfather"], rules: "You are the Mafia leader. Wake up at night with your team to eliminate a player. Your special advantage: if investigated by the Sheriff, you will appear as an innocent Townsfolk. Deceive the town and lead the Mafia to victory." },
  Sheriff: { name: "Sheriff", art: ["sheriff"], rules: "You are the town investigator. Wake up each night to check one player's true alignment or to shoot. Use this secret knowledge during the day to guide the town's vote against the Mafia, without exposing yourself to assassination." },
  Doctor: { name: "Doctor", art: ["doctor"], rules: "You are the town's protector. Wake up each night and choose one player to save. If the Mafia targets that person, they will survive the attack. Anticipate the Mafia's moves to protect valuable Townsfolk and keep yourself alive." },
  Courtesan: { name: "Courtesan", art: ["courtesan"], rules: "You are the town role-blocker. Wake up each night to distract one player, canceling their night ability. Strategically block Mafia actions without hindering key Townsfolk." },
  SerialKiller: { name: "Serial Killer", art: ["serialkiller"], rules: "You are an independent threat playing only for yourself. Wake up each night to murder one player. You belong to neither the Town nor the Mafia; your goal is to deceive everyone and outlive all other players to be the last person standing." },
  Immortal: { name: "Immortal", art: ["immortal"], rules: "You are a highly resilient Townsfolk. Your special advantage is that you cannot be murdered by the Mafia during the night phase. Use your immunity to draw their attacks and boldly help the town expose the killers, but be careful: you can still be eliminated by a daytime vote." },
  Fool: { name: "Fool", art: ["fool"], rules: "You are an independent trickster with a twisted goal. You do not want to survive; your sole objective is to manipulate the town into voting to execute you during the daytime phase. If you are successfully lynched by the village, you win the game." },
};

export const nightTexts = {
  Mafia: "You are the mafia, choose the player you want to kill tonight",
  Godfather: "You are the godfather, choose the player you want to kill tonight",
  Sheriff: "You are the sheriff, choose the player you want to check or kill tonight",
  Doctor: "You are the doctor, choose the player you want to heal tonight",
  Courtesan: "You are the courtesan, choose the player you want to visit tonight",
  SerialKiller: "You are the serial killer, choose the player you want to kill tonight",
};

export const winnerTexts = {
  None: "The game is over",
  Town: "The town wins!",
  Mafia: "The mafia wins!",
  SerialKiller: "The serial killer wins!",
  Fool: "The fool wins!",
  Draw: "Nobody survived",
};
