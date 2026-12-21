-- Difficulty presets (P40, D12)
INSERT INTO difficulty_presets (id, display_name, enemy_health_mult, enemy_damage_mult, xp_gain_mult, amber_drop_mult, death_durability_loss) VALUES
('easy',   'Fácil',   0.75, 0.75, 1.15, 1.15, 0.15),
('normal', 'Normal',  1.00, 1.00, 1.00, 1.00, 0.25),
('hard',   'Difícil', 1.35, 1.35, 0.90, 0.95, 0.35);
