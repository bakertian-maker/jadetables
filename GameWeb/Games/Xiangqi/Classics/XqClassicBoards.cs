namespace GameWeb.Games.Xiangqi.Classics;

public static partial class XqClassics
{
    const string DrawVerdict = "The published solution ends in a draw.", WinVerdict = "The published solution wins for Red.";

    /// <summary>
    /// More boards from 百局象棋谱 (1801). Each published solution was played through our rules, and the computer then
    /// played on from its end several times; boards where that didn't bear out the verdict were left out.
    /// </summary>
    static IEnumerable<XqClassic> More() =>
    [
        Draw("ten-sides", "Ambush from Ten Sides", "1c1a1k3/3PP4/b1PP1rP2/9/9/9/4n3C/R3B3R/4p4/1p1K5 w - - 0 1",
            "e8f8 f7f8 i3f3 f8i8 g7f7 f9e9 a2d2 e3c2 d2c2 i8i2 d8e8 d9e8 f3e3 e9f9 e3e1 b9d9 d7e7 e8d7 c2d2 i2e2 e1f1 f9e9 c7d7 a7c5 d2d6 b0c0 d0d1 e2e6 f1f2 e6d6 d1e1 d6e6 f2e2 c5e7 f7f8 d9a9 e1d1 a9d9 d1e1 d9a9 e1d1 a9a8 d7e7 e6e2 e7e8 e2e8 f8e8 e9e8"),
        Draw("mount-qi", "Six Campaigns to Mount Qi", "2b1k4/3naP3/b3c4/p1p3p2/7CR/8R/P1P3P1P/2r1p4/4p4/3K5 w - - 0 1",
            "i5i9 e8f9 h5h9 f9e8 f8f9 e9f9 h9h2 f9f8 i4f4 e7f7 h2c2 e2d2 i9i8 f8f9 f4f7 e8f7 i8d8 d2c2 d8d1 e1d1 d0d1 a6a5 i3i4 c9e7 i4i5 g6g5 i5h5 c6c5 h5h6 f7e8"),
        Draw("zhou-yu", "Angering Zhou Yu Three Times", "rc3k1P1/4P2n1/4b1P2/8R/8R/9/p5P2/4Br2C/4p4/1p1K5 w - - 0 1",
            "i5f5 h8f7 i6c6 b0c0 c6c0 b9h9 e8f8 f9e9 i2i9 h9h0 f5f2 a9a7 f8f9 e9f9 f2f7 f9e9 c0c9 e7c9 i9c9 a7f7 g7f7 e9e8 c9c5 a3b3 e2c4 h0h3 g3g4 h3c3 c4e2 c3c2 c5e5 e1f1 g4g5 b3c3 g5f5 c3d3 f5f6 d3d2 f6e6 e8d8 e6d6 c2e2 f7f8 d8d9 d6d7 d9e9 e5e8 e2e4 d0e0 d2d1 d7e7 e4h4 e8c8 e9d9 e7d7 f1e1 e0f0 d1d0 c8e8 d0e0 e8e0 h4d4 e0b0 d4d0 f8e8 e1d1 d7d8 d0d8 e8d8 d9d8 f0f1"),
        Draw("eight-tigers", "Eight Tigers March West", "4rk3/3P5/b3bPP2/9/9/N7C/9/4n3C/1c1p1r3/4K1R1R w - - 0 1",
            "i2f2 f1f2 i4f4 e2f4 f7f8 f9f8 g7g8 f8f9 g8f8 f9f8 d8e8 e9e8 g0g8 f8f9 i0i9 e7g9 g8e8 f2e2 e8e2 f4e2 i9g9 f9f8 a4c3 e2g1 g9g1 b1g1 c3d1"),
        Draw("erlang", "Erlang Carries the Mountains", "4R4/3ca4/4ka3/5P3/5RbC1/9/4P4/3ABA3/3r1p1r1/4K4 w - - 0 1",
            "f6e6 e7d7 f5f7 e8f7 e9e7 g5e7 e6d6 d8d6 h5d5 d6e6 d5d1 e6d6 d1h1"),
        Draw("ask-the-way", "Stop the Chariot, Ask the Way", "4k4/N3an3/3ab4/9/9/7CR/4P4/5p2B/p3r4/3R1K3 w - - 0 1",
            "i4i9 f8h9 i9h9 e7g9 h9g9 e8f9 g9g1 e1g1 d0d7 g1h1 h4g4 f2f1 f0e0 f1e1 e0d0 f9e8 d7g7 h1h0 g4g0 h0h2 g0g2 a1b1 a8b6 e9f9 b6c4 b1c1 c4b2 f9f8 g7g9 h2i2 e3e4 i2i4 g2g4 i4i7 g4g7 f8f7 e4e5 i7h7 e5e6 f7f8 e6e7 e8d9 g9g8 f8f9 e7f7 f9e9 f7e7 e9f9"),
        Draw("five-soldiers", "Five Soldiers Capture the King", "3ck1P2/3n1PP2/3P2P2/9/9/7R1/3p3R1/3n3C1/4r4/3K5 w - - 0 1",
            "h3e3 d3e3 f8e8 e9e8 d7d8 e8d8 h4e4 e1e0 d0d1 e3e2 g7f7 e2e1 e4e1 e0e1 d1e1 d2f3 h2f2 d9a9 g8f8 a9a8 f7e7 a8f8 e7e8 d8d7 e8f8"),
        Draw("seven-kingdoms", "Seven Kingdoms Seek Talent", "3rk4/P2n1PC2/b4a3/9/9/2p6/3r5/B1pn2R2/2p4p1/3KCp3 w - - 0 1",
            "g2e2 d3e3 e2e3 d2e4 e0e4 d9b9 e4d4 d8e6 e3e6 e9d9 a8b8 c2d2 e6e1 d2d1 e1d1 c1d1 d0d1 b9b8 g8b8 c4d4 b8b1 h1h0"),
        Draw("seven-swallows", "Golden Man and Seven Swallows", "3k5/4RP3/4PP3/9/9/9/6n2/3A1K3/5p3/c8 w - - 0 1",
            "e8e9 d9e9 d2e1 a0e0 f8e8 e9d9 e7d7 e0e8 f7f8 g3e4 f2f1 e4f6 f8e8 f6d7"),
        Draw("single-cannon", "Single Cannon, Six Sorties", "1P1k1Cb2/4PP3/P3b4/4R3P/4R4/6B2/6p2/4B4/1p1r1pp2/4KA3 w - - 0 1",
            "f9f1 g1f1 e5d5 d1d5 f0e1 b1c1 e6f6 f1e1 e0e1 d5d1 e1e0 g3g2 e2c4 d1d0 e0e1 c1d1 e1f1 g2g1 f1f2 d0f0 f2e2 f0f6 a7b7 f6e6 e2f2 e6i6 f8f9 i6f6 f2e2 f6f9 b7c7 f9e9 e8e9 d9e9 c7d7 e9e8"),
        Draw("low-horse", "Low Horse, Six Sorties", "1P1k2b2/4PP2N/P3b4/4R4/4R4/6B2/6p2/4BA3/1p1r1p3/4K4 w - - 0 1",
            "e5d5 d1d5 f2e1 b1c1 e6f6 f1e1 e0e1 d5d1 e1e0 g3g2 e2c4 d1d0 e0e1 c1d1 e1f1 g2g1 f1f2 d0f0 f2e2 f0f6 a7b7 f6e6 e2f2 g9i7 i8g9 i7g9 f8f9 e6f6 f2e2 f6f9 b7c7 f9e9 e8e9 d9e9"),
        Draw("two-cannons", "Two Cannons Race Ahead", "1P1c1k3/4P4/2PP1r3/9/5rP1C/8C/8R/3p5/4p4/3K3Rp w - - 0 1",
            "i5f5 f7f5 e8e9 f9e9 i3e3 e9f9 e3e1 f5f4 h0e0 d2e2 d7e7 d9d6 i4i3 f4f3 i3i4 d6d4 g5f5 e2d2 e1d1 f3f1 e0e5 f1f0 e5e0 d2d1 d0d1 f0e0 i4f4 f9e9 c7d7 e0e6 b9c9 e6d6 d1e1 d4e4 f4f0 d6e6 e1f1 e4e7 f5f6 e6f6 f0f6 e9e8"),
        Win("eight-immortals", "Eight Immortals Cross the Sea", "3a5/3k1C3/2Pa1RP2/9/9/9/p6p1/9/1p2r4/3K2B2 w - - 0 1",
            "f7f1 e1e3 c7d7 d8e8 d7d8 e8e9 f8e8 d9e8 f1b1 e3d3 d0e0 d3d8 b1i1 e9f9 i1i9 f9f8 g7g8 f8f7 i9i7"),
        Win("seven-sages", "Seven Sages Through the Pass", "C2k1ab2/1R2a4/1R2b1P2/4C4/N8/2P6/9/4B4/2cpAp1r1/4KABc1 w - - 0 1",
            "b7d7 e8d7 b8b9 e7c9 b9c9 d9d8 a5b7 d8e8 c9e9 e8f8 g7g8 f8f7 b7d6 d7e8 e9e8 f9e8 a9e9 e8d7 e6e8"),
        Win("jade-returned", "The Jade Returned to Zhao", "2bak2r1/4aP2R/2R1b4/6p1p/1Np6/2C6/8P/9/3pr4/5K2c w - - 0 1",
            "i8i9 h9i9 c7e7 c5c4 b5d6 e1f1 f0f1 i0c0 e7c7 e8d7 c7d7 i9h9 d7h7 h9g9 h7f7 d9e8 f8e8 e9d9 f7d7"),
        Win("twelve-railings", "Twelve Railings", "3a1k3/4a4/8b/7RN/6b1R/9/9/9/1c2p4/1p1K5 w - - 0 1",
            "h6h9 i7g9 i6h8 f9e9 h9g9 e8f9 h8f7 e9e8 i5i8 e8e7 i8c8"),
        Win("four-bandits", "Four Bandits Capture the King", "2P1rk1P1/3P2P2/4b4/2p3P2/6b2/8R/4p3R/4n3C/3p1r3/4K1B2 w - - 0 1",
            "g8g9 e7g9 h9g9 f9f8 i4i8 f8f7 i3i7 g5i7 i8i7 f7f8 i7i8 f8f7 g6g7 f7e7 i2i7 f1f7 i7f7 e7d7 f7f9 d1d0 e0e1 e2g3 d8e8 e9c9 i8f8 d7e7 f9e9"),
        Win("lanterns", "Young Friends Watch the Lanterns", "3k4C/2P1a4/3ab4/3P5/9/7R1/9/5p3/pp2rnc2/3K5 w - - 0 1",
            "h4h9 e7g9 h9g9 e8f9 g9g1 f9e8 g1g9 e8f9 i9f9 f2g2 c8d8 d9d8 d6d7 d8e8 d7d8 e8f8 f9f1 b1b0 f1f0 a1b1 g9g2 f8f7 f0b0 b1b0 g2c2 e1e3 d0d1 e3d3 d1e1 d3e3 e1d1 e3e5 c2i2 e5e0 i2f2 f7e7 f2f9 e0g0 f9e9 e7f7 d1e1"),
    ];

    static XqClassic Draw(string key, string name, string fen, string line) => new(key, name, fen, "", DrawVerdict, [line]);

    static XqClassic Win(string key, string name, string fen, string line) =>
        new(key, name, fen, "", WinVerdict, [line]) { Goal = XqClassicGoal.RedWins };
}
