using GameWeb.Games.Go;
using Xunit;

namespace GameWeb.Tests;

public class GoTests
{
    static GoGame Game(int size = 9, string moves = "", double komi = 7.5, int handicap = 0)
    {
        var g = new GoGame(new GoSettings { Size = size, Komi = komi, Handicap = handicap });
        if (moves.Length > 0) g.PlayForTest(moves);
        return g;
    }

    static int P(GoGame g, string name) => GoGame.Parse(name, g.Size);

    [Fact]
    public void Names_skip_the_letter_I()
    {
        var g = Game(19);
        Assert.Equal("J10", g.Name(P(g, "J10")));
        Assert.Equal("T1", g.Name(18 * 19 + 18));
        Assert.Equal("A19", g.Name(0));
        Assert.Equal(GoGame.PassMove, GoGame.Parse("pass", 19));
    }

    [Fact]
    public void A_stone_with_no_liberties_is_captured()
    {
        // White E5 surrounded by Black D5, F5, E6, E4.
        var g = Game(9, "D5 E5 F5 A1 E6 A2 E4");
        Assert.Equal(0, g.At(P(g, "E5")));
        Assert.Equal(1, g.Captures(GoSide.Black));
    }

    [Fact]
    public void A_chain_is_captured_together()
    {
        // White E5-E6 chain, surrounded.
        var g = Game(9, "D5 E5 D6 E6 F5 A1 F6 A2 E7 A3 E4");
        Assert.Equal(0, g.At(P(g, "E5")));
        Assert.Equal(0, g.At(P(g, "E6")));
        Assert.Equal(2, g.Captures(GoSide.Black));
    }

    [Fact]
    public void Corner_stones_have_two_liberties()
    {
        var g = Game(9, "A1 A2 J9 B1");
        Assert.Equal(0, g.At(P(g, "A1")));
    }

    [Fact]
    public void Suicide_is_not_allowed()
    {
        // Black stones around E5; White may not play into it.
        var g = Game(9, "D5 A1 F5 A2 E6 A3 E4");
        Assert.False(g.IsLegal(GoSide.White, P(g, "E5")));
        Assert.False(g.Play(GoSide.White, P(g, "E5")));
        Assert.True(g.IsLegal(GoSide.White, P(g, "J9")));
    }

    [Fact]
    public void A_move_that_captures_is_not_suicide()
    {
        // White B1 and A2 each have only the corner A1 left; Black A1 has no empty neighbour but captures both.
        var g = Game(9, "C1 B1 B2 A2 A3 J9");
        Assert.True(g.IsLegal(GoSide.Black, P(g, "A1")));
        g.Play(GoSide.Black, P(g, "A1"));
        Assert.Equal(1, g.At(P(g, "A1")));
        Assert.Equal(0, g.At(P(g, "B1")));
        Assert.Equal(0, g.At(P(g, "A2")));
        Assert.Equal(2, g.Captures(GoSide.Black));
    }

    [Fact]
    public void Ko_cannot_be_retaken_at_once()
    {
        // Black: D5 E6 E4. White: F5 F6 F4 ... build the ko shape from the rules page.
        //   . X O .
        //   X o * O
        //   . X O .
        var g = Game(9, "E6 F6 D5 G5 E4 F4 J9 E5 F5");
        // Black F5 captured White E5.
        Assert.Equal(0, g.At(P(g, "E5")));
        Assert.Equal(1, g.At(P(g, "F5")));
        // White may not take back at E5 straight away.
        Assert.False(g.IsLegal(GoSide.White, P(g, "E5")));
        g.Play(GoSide.White, P(g, "A1"));
        g.Play(GoSide.Black, P(g, "A9"));
        // After a move elsewhere, the retake is allowed.
        Assert.True(g.IsLegal(GoSide.White, P(g, "E5")));
        Assert.True(g.Play(GoSide.White, P(g, "E5")));
        Assert.Equal(0, g.At(P(g, "F5")));
    }

    [Fact]
    public void Two_passes_start_counting_and_agreement_ends_the_game()
    {
        var g = Game(9, "E5 pass");
        Assert.Equal(GoPhase.Playing, g.Phase);
        g.Pass(GoSide.Black);
        Assert.Equal(GoPhase.Scoring, g.Phase);
        Assert.True(g.Accept(GoSide.Black));
        Assert.False(g.IsOver);
        Assert.True(g.Accept(GoSide.White));
        Assert.True(g.IsOver);
        // One black stone owns the whole empty board: 81 against 7.5.
        Assert.Equal(81, g.FinalScore!.BlackArea);
        Assert.Equal(7.5, g.FinalScore.WhiteArea);
        Assert.Equal(GoSide.Black, g.Winner);
        Assert.Equal(GoEnd.Score, g.End);
    }

    [Fact]
    public void Area_counting_counts_stones_and_surrounded_points()
    {
        // A wall down column E: Black on E, White on F. Black owns A–E (45), White F–J (36).
        var moves = new List<string>();
        for (int row = 1; row <= 9; row++) { moves.Add($"E{row}"); moves.Add($"F{row}"); }
        var g = Game(9, string.Join(' ', moves));
        var s = g.Score();
        Assert.Equal(9, s.BlackStones);
        Assert.Equal(36, s.BlackTerritory);
        Assert.Equal(9, s.WhiteStones);
        Assert.Equal(27, s.WhiteTerritory);
        Assert.Equal(45 - 36 - 7.5, s.Margin);
        Assert.Equal(GoSide.Black, s.Winner);
    }

    [Fact]
    public void Points_touching_both_colours_are_neutral()
    {
        var g = Game(9, "A1 J9");
        var s = g.Score();
        Assert.Equal(0, s.BlackTerritory);
        Assert.Equal(0, s.WhiteTerritory);
        Assert.Equal(0, s.Owner[P(g, "E5")]);
    }

    [Fact]
    public void Dead_stones_are_taken_off_and_their_points_change_sides()
    {
        // Wall as above, plus a lone white stone inside Black's area at B5.
        var moves = new List<string>();
        for (int row = 1; row <= 9; row++) { moves.Add($"E{row}"); moves.Add($"F{row}"); }
        moves.Add("pass"); moves.Add("B5"); moves.Add("pass"); moves.Add("pass");
        var g = Game(9, string.Join(' ', moves));
        Assert.Equal(GoPhase.Scoring, g.Phase);
        // Not marked: B5 spoils Black's whole area.
        Assert.Equal(0, g.Score().BlackTerritory);
        Assert.True(g.ToggleDead(GoSide.Black, P(g, "B5")));
        Assert.Contains(P(g, "B5"), g.Dead);
        var s = g.Score();
        Assert.Equal(36, s.BlackTerritory);
        Assert.Equal(9, s.WhiteStones);
        // Toggling again brings it back to life, and resets agreement.
        g.Accept(GoSide.White);
        g.ToggleDead(GoSide.White, P(g, "B5"));
        Assert.Empty(g.Dead);
        Assert.False(g.HasAccepted(GoSide.White));
    }

    [Fact]
    public void Resume_goes_back_to_playing_with_the_other_player_to_move()
    {
        var g = Game(9, "E5 pass pass");
        Assert.Equal(GoPhase.Scoring, g.Phase);
        Assert.True(g.Resume(GoSide.Black));
        Assert.Equal(GoPhase.Playing, g.Phase);
        Assert.Equal(GoSide.White, g.ToMove);
        Assert.Equal(0, g.ConsecutivePasses);
    }

    [Fact]
    public void Resign_ends_the_game()
    {
        var g = Game(9, "E5");
        Assert.True(g.Resign(GoSide.White));
        Assert.Equal(GoSide.Black, g.Winner);
        Assert.Equal(GoEnd.Resigned, g.End);
        Assert.False(g.Play(GoSide.White, P(g, "C3")));
    }

    [Fact]
    public void Handicap_stones_go_on_the_star_points_and_White_moves_first()
    {
        var g = Game(19, handicap: 4, komi: 0.5);
        Assert.Equal(4, g.Handicap);
        Assert.Equal(GoSide.White, g.ToMove);
        foreach (var name in new[] { "Q16", "D4", "Q4", "D16" }) Assert.Equal(1, g.At(P(g, name)));
        Assert.Equal(4, g.BoardCopy().Count(b => b == 1));
        var nine = Game(9, handicap: 9);
        Assert.Equal(5, nine.Handicap);   // at most 5 on 9×9
    }

    [Fact]
    public void Moves_out_of_turn_or_on_stones_are_refused()
    {
        var g = Game(9, "E5");
        Assert.False(g.Play(GoSide.Black, P(g, "C3")));
        Assert.False(g.Play(GoSide.White, P(g, "E5")));
        Assert.False(g.Play(GoSide.White, 81));
        Assert.False(g.Pass(GoSide.Black));
    }

    [Fact]
    public void Positional_superko_forbids_repeating_a_whole_board()
    {
        // Every board position is remembered; replaying one is illegal.
        var g = Game(9, "E6 F6 D5 G5 E4 F4 J9 E5 F5");
        var copy = g.BoardClone();
        Assert.True(g.WouldRepeat(copy));
    }

    [Fact]
    public void The_computer_plays_legal_moves_and_finishes_games_at_every_size()
    {
        foreach (var size in GoSettings.Sizes)
        {
            var g = Game(size);
            var rng = new Random(size);
            int moves = 0;
            while (g.Phase == GoPhase.Playing && moves < 40)
            {
                var d = GoBot.Decide(g, GoLevel.Beginner, new GoSearchLimits(150, TimeSpan.FromSeconds(1), 50_000), rng);
                Assert.False(d.IsResign && moves < 10);
                bool ok = d.IsResign ? g.Resign(g.ToMove) : d.IsPass ? g.Pass(g.ToMove) : g.Play(g.ToMove, d.Move);
                Assert.True(ok);
                moves++;
            }
            Assert.True(moves > 0);
        }
    }

    [Fact]
    public void The_computer_captures_a_stone_in_atari()
    {
        // White E5 in atari (Black D5, F5, E6). Black to move should take it at E4.
        var g = Game(9, "D5 E5 F5 A1 E6 A9");
        var d = GoBot.Decide(g, GoLevel.Medium, new GoSearchLimits(2000, TimeSpan.FromSeconds(3), 100_000), new Random(1));
        Assert.Equal(P(g, "E4"), d.Move);
    }

    [Fact]
    public void The_computer_saves_its_own_stone_in_atari()
    {
        // Black E5 in atari from White D5, F5, E6; Black to move escapes at E4.
        var g = Game(9, "E5 D5 A1 F5 A9 E6");
        var d = GoBot.Decide(g, GoLevel.Medium, new GoSearchLimits(2000, TimeSpan.FromSeconds(3), 100_000), new Random(2));
        Assert.Equal(P(g, "E4"), d.Move);
    }

    static string Wall(string first, string second)
    {
        var moves = new List<string>();
        for (int row = 1; row <= 9; row++) { moves.Add($"{first}{row}"); moves.Add($"{second}{row}"); }
        return string.Join(' ', moves);
    }

    [Fact]
    public void The_computer_passes_back_when_the_board_is_settled_and_it_is_winning()
    {
        // Black on F (36 points), White on E (45 + komi): White wins. Black passes; White should pass too.
        var g = Game(9, Wall("F", "E") + " pass");
        Assert.Equal(GoSide.White, g.ToMove);
        var d = GoBot.Decide(g, GoLevel.Medium, new GoSearchLimits(3000, TimeSpan.FromSeconds(3), 100_000), new Random(3));
        Assert.True(d.IsPass);
    }

    [Fact]
    public void The_computer_does_not_pass_into_a_loss()
    {
        // Black on E (45), White on F (36 + 7.5): Black wins by 1.5. Black passes; White passing would lose.
        var g = Game(9, Wall("E", "F") + " pass");
        var d = GoBot.Decide(g, GoLevel.Medium, new GoSearchLimits(3000, TimeSpan.FromSeconds(3), 100_000), new Random(4));
        Assert.False(d.IsPass);
    }

    [Fact]
    public void Dead_stone_estimate_finds_a_hopeless_stone()
    {
        var moves = new List<string>();
        for (int row = 1; row <= 9; row++) { moves.Add($"E{row}"); moves.Add($"F{row}"); }
        moves.Add("pass"); moves.Add("B5"); moves.Add("pass"); moves.Add("pass");
        var g = Game(9, string.Join(' ', moves));
        var dead = GoBot.EstimateDead(g, 300);
        Assert.Contains(P(g, "B5"), dead);
        Assert.DoesNotContain(P(g, "E5"), dead);
        Assert.DoesNotContain(P(g, "F5"), dead);
        // The computer as White agrees to its own stone being dead (that's its own estimate) …
        g.SetDead(dead);
        Assert.True(GoBot.AcceptsMarking(g, GoSide.White, dead));
        // … but not to its wall being marked dead.
        g.ToggleDead(GoSide.Black, P(g, "F5"));
        Assert.False(GoBot.AcceptsMarking(g, GoSide.White, dead));
        Assert.True(GoBot.AcceptsMarking(g, GoSide.Black, dead));
    }

    [Fact]
    public void Search_limits_shrink_when_moves_are_queuing()
    {
        var calm = GoBot.Limits(GoLevel.Difficult, 9, 1);
        var busy = GoBot.Limits(GoLevel.Difficult, 9, 3);
        var swamped = GoBot.Limits(GoLevel.Difficult, 9, 100);
        Assert.True(busy.Playouts < calm.Playouts);
        Assert.Equal(calm.Playouts / 4, swamped.Playouts);   // never below a quarter
        Assert.True(GoBot.Limits(GoLevel.Beginner, 19).Playouts < GoBot.Limits(GoLevel.Medium, 19).Playouts);
    }

    [Fact]
    public async Task The_engine_runs_jobs_one_after_another_on_its_own_thread()
    {
        int running = 0, most = 0;
        var jobs = Enumerable.Range(0, 6).Select(_ => GoEngine.Run(load =>
        {
            int now = Interlocked.Increment(ref running);
            most = Math.Max(most, now);
            Thread.Sleep(20);
            Interlocked.Decrement(ref running);
            return Thread.CurrentThread.Name;
        })).ToList();
        var names = await Task.WhenAll(jobs);
        Assert.Equal(1, most);
        Assert.All(names, n => Assert.StartsWith("Go engine", n));
    }

    [Fact]
    public void After_play_goes_on_the_computer_plays_again_rather_than_passing()
    {
        // Both passed, then Black asked to keep playing: there is plenty left to play for.
        var g = Game(9, "E5 C3 pass pass");
        Assert.True(g.Resume(GoSide.Black));
        var copy = g.Clone();
        Assert.Equal(GoPhase.Playing, copy.Phase);
        Assert.Equal(g.ToMove, copy.ToMove);
        Assert.Equal(g.BoardCopy(), copy.BoardCopy());
        Assert.False(copy.LastWasPass);
        var d = GoBot.Decide(copy, GoLevel.Medium, new GoSearchLimits(500, TimeSpan.FromSeconds(3), 50_000), new Random(5));
        Assert.True(d.Move >= 0);
        // The copy is its own game: playing on it leaves the first alone.
        Assert.True(copy.Play(copy.ToMove, d.Move));
        Assert.Equal(0, g.At(d.Move));
    }

    [Fact]
    public void The_stones_a_move_takes_are_counted_for_that_move_only()
    {
        var g = Game(9, "D5 E5 F5 A1 E6 A9");
        Assert.Equal(0, g.LastCaptured);
        g.PlayForTest("E4");
        Assert.Equal(1, g.LastCaptured);
        g.PlayForTest("pass");
        Assert.Equal(0, g.LastCaptured);
    }

    [Fact]
    public async Task Hints_stay_the_same_until_the_next_move()
    {
        var room = new GoRoom("TEST", new GoRoomSettings { QuickPlay = true, Size = 9, PlayerSide = GoSide.Black });
        room.Connect("p1", "Ann");
        var first = await room.HintAsync("p1");
        Assert.NotNull(first);
        Assert.Equal(first, await room.HintAsync("p1"));
        Assert.Null(await room.HintAsync("someone else"));
    }

    [Fact]
    public void On_the_bigger_boards_the_computer_opens_in_the_corners()
    {
        foreach (int size in new[] { 13, 19 })
        {
            var g = Game(size);
            var limits = new GoSearchLimits(50, TimeSpan.FromSeconds(1), 10_000);
            var corners = new HashSet<(bool, bool)>();
            for (int k = 0; k < 4; k++)
            {
                int p = GoBot.Decide(g, GoLevel.Difficult, limits, new Random(k)).Move;
                int r = p / size, c = p % size;
                Assert.InRange(Math.Min(r, size - 1 - r), 2, 3);
                Assert.InRange(Math.Min(c, size - 1 - c), 2, 3);
                corners.Add((r > size / 2, c > size / 2));
                Assert.True(g.Play(g.ToMove, p));
            }
            Assert.Equal(4, corners.Count);   // a corner each time
        }
        // With a stone in atari there is something to work out, so it searches.
        var fight = Game(19, "K10 K11 A1 L10 A19 J10");
        Assert.True(GoBot.Decide(fight, GoLevel.Medium, new GoSearchLimits(50, TimeSpan.FromSeconds(1), 10_000), new Random(1)).Playouts > 0);
    }
}
