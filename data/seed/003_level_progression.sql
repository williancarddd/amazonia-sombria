-- Leveling curve 1..15 (P21: campaign closes ~10; 11..15 via side hunts in Breu).
-- V61: skill points only at EVEN Graus (2, 4, ..., 14 = 7 points; odd Graus give 0) because the Raízes do Caminho
-- offer a choice only at even Graus; with the same-element Mastery point that is 8 points for 7 choices (the Grau 14
-- apex costs 2). Attribute points are unchanged (2 per Grau).
INSERT INTO level_progression (level, required_total_xp, attribute_points_gained, skill_points_gained) VALUES
(1,      0, 0, 0),
(2,    120, 2, 1),
(3,    290, 2, 0),
(4,    520, 2, 1),
(5,    820, 2, 0),
(6,   1200, 2, 1),
(7,   1680, 2, 0),
(8,   2280, 2, 1),
(9,   3020, 2, 0),
(10,  3920, 2, 1),
(11,  5050, 2, 0),
(12,  6450, 2, 1),
(13,  8150, 2, 0),
(14, 10200, 2, 1),
(15, 12650, 2, 0);
