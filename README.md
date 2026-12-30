# Mafia Party

**Play it:** https://mafia-party-a6cm.onrender.com (free hosting, the first load can take up to a minute)

A web app that helps you play Mafia with friends in the same room.

![Creating a room, a role card, the night and the host's screen](docs/screens.png)

## Why

I often play Mafia with a big group of friends, and with that many people the host kept mixing up what had happened in the game. So I decided to make an app that makes life easier for both the host and the players.

- **The host** creates a room and shares the link. The host sees every role and exactly what happened each night, starts the one-minute timer for each speaker and runs the vote.
- **Players** open the link on their phones, get a random role and make their night choices in secret.

## Features

- 9 roles: Townsfolk, Mafia, Godfather, Sheriff, Doctor, Courtesan, Serial Killer, Immortal, Fool
- 4 to 20 players; the host chooses which additional roles to use
- the app applies the night rules itself: healing, blocking, immunity, who dies
- full history of nights and votes for the host
- a player or the host can come back after losing connection
- bots for empty seats, handy for trying the app alone

## Run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

    dotnet run --project src/Mafia.Server --urls http://0.0.0.0:5090

Open http://localhost:5090, create a room and add bots. Phones on the same Wi-Fi can join at `http://<your computer's IP>:5090`.

Run the tests:

    dotnet test

Play thousands of bot games to look for crashes and check the balance:

    dotnet run --project src/Mafia.Simulator
## How it works

| Project | What it does |
| --- | --- |
| `Mafia.Core` | The rules as a state machine. Knows nothing about the network or the UI. |
| `Mafia.Server` | ASP.NET Core and SignalR: rooms, timer, reconnection, and the web client in plain JavaScript. |
| `Mafia.Simulator` | Plays bot-only games in the console. |
| `Mafia.Tests` | xUnit tests of the rules and the rooms. |

- **Players cannot peek.** The server builds a separate view for each player, so other people's roles never reach their browser. Bots decide from the same view and cannot cheat either.
- **Commands do not collide.** Taps from many phones and the timer arrive on different threads, so each room handles them one at a time.
- **No database.** A room lives in memory for one evening and is removed after three hours without activity.

## Why are there bots?

So you can see how the app works and get used to it before a real game with friends.

## Design and AI

I designed the whole mobile version myself in Figma. I generated the character art with several AI models and mostly chose the Gemini Pro versions. Claude analysed my Figma design and generated the main architecture and code. I then corrected some rules, and wrote tests for them.

Font: [Savate](https://github.com/maxesnee/savate), SIL Open Font License.

## What's next

A better design for desktop.
