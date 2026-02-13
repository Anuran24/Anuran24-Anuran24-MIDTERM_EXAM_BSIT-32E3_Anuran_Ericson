using BowlingApp.API.Data;
using BowlingApp.API.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BowlingApp.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class GameController : ControllerBase
    {
        private readonly BowlingContext _context;

        public GameController(BowlingContext context)
        {
            _context = context;
        }

        // ==============================
        // CREATE GAME
        // ==============================
        [HttpPost]
        public async Task<ActionResult<Game>> CreateGame([FromBody] List<string> playerNames)
        {
            if (playerNames == null || playerNames.Count == 0)
                return BadRequest("At least one player required.");

            if (playerNames.Count > 4)
                return BadRequest("Maximum 4 players allowed.");

            var game = new Game
            {
                DatePlayed = DateTime.Now,
                IsFinished = false,
                Players = new List<Player>()
            };

            foreach (var name in playerNames)
            {
                if (string.IsNullOrWhiteSpace(name))
                    return BadRequest("Player name cannot be empty.");

                var player = new Player
                {
                    Name = name.Trim(),
                    Frames = Enumerable.Range(1, 10)
                        .Select(i => new Frame
                        {
                            FrameNumber = i
                        })
                        .ToList()
                };

                game.Players.Add(player);
            }

            _context.Games.Add(game);
            await _context.SaveChangesAsync();

            return await GetGame(game.Id);
        }

        // ==============================
        // GET GAME
        // ==============================
        [HttpGet("{id}")]
        public async Task<ActionResult<Game>> GetGame(int id)
        {
            var game = await _context.Games
                .Include(g => g.Players)
                .ThenInclude(p => p.Frames.OrderBy(f => f.FrameNumber))
                .FirstOrDefaultAsync(g => g.Id == id);

            if (game == null) return NotFound();

            CalculateScores(game);
            return Ok(game);
        }

        // ==============================
        // ROLL
        // ==============================
        [HttpPost("{gameId}/roll")]
        public async Task<IActionResult> Roll(int gameId, [FromBody] RollRequest request)
        {
            if (request.Pins < 0 || request.Pins > 10)
                return BadRequest("Pins must be between 0 and 10.");

            var game = await _context.Games
                .Include(g => g.Players)
                .ThenInclude(p => p.Frames.OrderBy(f => f.FrameNumber))
                .FirstOrDefaultAsync(g => g.Id == gameId);

            if (game == null)
                return NotFound("Game not found.");

            var orderedPlayers = game.Players.OrderBy(p => p.Id).ToList();
            Player? player = null;

            // 1️⃣ Try PlayerId (REAL DB ID)
            if (request.PlayerId.HasValue)
            {
                player = orderedPlayers.FirstOrDefault(p => p.Id == request.PlayerId.Value);
            }

            // 2️⃣ Try PlayerIndex (0-based)
            if (player == null && request.PlayerIndex.HasValue)
            {
                if (request.PlayerIndex >= 0 && request.PlayerIndex < orderedPlayers.Count)
                    player = orderedPlayers[request.PlayerIndex.Value];
            }

            // 3️⃣ Try PlayerName
            if (player == null && !string.IsNullOrWhiteSpace(request.PlayerName))
            {
                player = orderedPlayers.FirstOrDefault(p =>
                    p.Name.Equals(request.PlayerName, StringComparison.OrdinalIgnoreCase));
            }

            if (player == null)
                return NotFound("Player not found.");

            var currentFrame = player.Frames
                .OrderBy(f => f.FrameNumber)
                .FirstOrDefault(f => !IsFrameComplete(f));

            if (currentFrame == null)
                return BadRequest("This player has finished the game.");

            // Roll Logic
            if (currentFrame.Roll1 == null)
            {
                currentFrame.Roll1 = request.Pins;
            }
            else if (currentFrame.Roll2 == null)
            {
                if (currentFrame.FrameNumber < 10 &&
                    currentFrame.Roll1 != 10 &&
                    currentFrame.Roll1 + request.Pins > 10)
                    return BadRequest("Invalid roll: exceeds 10 pins.");

                if (currentFrame.FrameNumber == 10 &&
                    currentFrame.Roll1 < 10 &&
                    currentFrame.Roll1 + request.Pins > 10)
                    return BadRequest("Invalid roll: exceeds 10 pins.");

                currentFrame.Roll2 = request.Pins;
            }
            else if (currentFrame.Roll3 == null)
            {
                if (currentFrame.FrameNumber != 10)
                    return BadRequest("Third roll only allowed in frame 10.");

                bool bonusAllowed =
                    currentFrame.Roll1 == 10 ||
                    (currentFrame.Roll1 + currentFrame.Roll2 == 10);

                if (!bonusAllowed)
                    return BadRequest("No third roll allowed.");

                currentFrame.Roll3 = request.Pins;
            }
            else
            {
                return BadRequest("Frame already complete.");
            }

            CalculateScores(game);

            game.IsFinished = game.Players.All(p =>
                p.Frames.All(f => IsFrameComplete(f)));

            await _context.SaveChangesAsync();

            return Ok(game);
        }

        // ==============================
        // FRAME COMPLETE CHECK
        // ==============================
        private bool IsFrameComplete(Frame f)
        {
            if (f.FrameNumber < 10)
                return f.Roll1 == 10 || f.Roll2 != null;

            if (f.Roll1 == null || f.Roll2 == null)
                return false;

            if (f.Roll1 == 10 || f.Roll1 + f.Roll2 == 10)
                return f.Roll3 != null;

            return true;
        }

        // ==============================
        // SCORE CALCULATION
        // ==============================
        private void CalculateScores(Game game)
        {
            foreach (var player in game.Players)
            {
                int total = 0;
                var frames = player.Frames.OrderBy(f => f.FrameNumber).ToList();

                for (int i = 0; i < frames.Count; i++)
                {
                    var f = frames[i];
                    if (f.Roll1 == null) break;

                    int frameScore = 0;

                    if (i < 9)
                    {
                        if (f.Roll1 == 10) // Strike
                        {
                            frameScore = 10 + GetNextRolls(frames, i, 2);
                        }
                        else if (f.Roll2 != null && f.Roll1 + f.Roll2 == 10) // Spare
                        {
                            frameScore = 10 + GetNextRolls(frames, i, 1);
                        }
                        else
                        {
                            frameScore = (f.Roll1 ?? 0) + (f.Roll2 ?? 0);
                        }
                    }
                    else
                    {
                        frameScore = (f.Roll1 ?? 0) +
                                     (f.Roll2 ?? 0) +
                                     (f.Roll3 ?? 0);
                    }

                    total += frameScore;
                    f.Score = total;
                }
            }
        }

        private int GetNextRolls(List<Frame> frames, int index, int needed)
        {
            return frames
                .Skip(index + 1)
                .SelectMany(f => new[] { f.Roll1, f.Roll2, f.Roll3 })
                .Where(r => r.HasValue)
                .Select(r => r.Value)
                .Take(needed)
                .Sum();
        }
    }

    public class RollRequest
    {
        public int? PlayerId { get; set; }      // REAL database ID only
        public int? PlayerIndex { get; set; }   // 0-based index
        public string? PlayerName { get; set; }
        public int Pins { get; set; }
    }
}
