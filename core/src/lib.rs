//! PulseBeat core: jugement, combo, score et stockage compact des objets de beatmap.
//! Une seule zone memoire par objet, aucune allocation par note.
//! Aucune dependance externe. Exporte une API C pour le client C#.
//!
//! Format beatmap texte (`.pbmap`):
//! - lignes `# ...` : commentaires ignores
//! - lignes `@cle:valeur` : metadonnees ignorees par le coeur (lues par le client)
//! - lignes `temps_ms,x,y,kind[,fin_ms[,x2,y2]]` :
//!     kind 0 = cercle / fruit / note mania
//!     kind 1 = slider Standard (fin_ms, x2, y2 = fin du glissement)
//!     kind 2 = spinner Standard (fin_ms = duree)

use std::slice;

pub const JUDGE_PERFECT: i32 = 0; // 300
pub const JUDGE_GOOD: i32 = 1; // 100
pub const JUDGE_OK: i32 = 2; // 50
pub const JUDGE_MISS: i32 = 3; // 0

pub const WINDOW_PERFECT: f64 = 45.0;
pub const WINDOW_GOOD: f64 = 90.0;
pub const WINDOW_OK: f64 = 140.0;

pub const KIND_CIRCLE: u8 = 0;
pub const KIND_SLIDER: u8 = 1;
pub const KIND_SPINNER: u8 = 2;

const MAX_OBJECTS: usize = 10_000;

#[derive(Clone, Copy)]
struct Note {
    time_ms: f64,
    end_ms: f64,
    x: f32,
    y: f32,
    x2: f32,
    y2: f32,
    kind: u8,
    col: u8,
}

/// Objet expose au client C# (layout C identique).
#[repr(C)]
#[derive(Clone, Copy)]
pub struct Obj {
    pub time_ms: f64,
    pub end_ms: f64,
    pub x: f32,
    pub y: f32,
    pub x2: f32,
    pub y2: f32,
    pub kind: u8,
    pub col: u8,
}

/// Etat expose au client C# (layout C).
#[repr(C)]
pub struct Stats {
    pub score: u32,
    pub combo: u32,
    pub max_combo: u32,
    pub hit_perfect: u32,
    pub hit_good: u32,
    pub hit_ok: u32,
    pub hit_miss: u32,
    pub accuracy: f32,
    pub progress: f32,
}

pub struct Game {
    notes: Vec<Note>,
    next: usize,
    score: u64,
    combo: u32,
    max_combo: u32,
    perfect: u32,
    good: u32,
    ok: u32,
    miss: u32,
}

impl Game {
    pub fn new() -> Self {
        Game {
            notes: Vec::new(),
            next: 0,
            score: 0,
            combo: 0,
            max_combo: 0,
            perfect: 0,
            good: 0,
            ok: 0,
            miss: 0,
        }
    }

    /// Charge un beatmap texte. Retourne le nombre d'objets ou -1 si invalide.
    pub fn load(&mut self, text: &str) -> i32 {
        self.reset();
        for raw in text.lines() {
            let line = raw.trim();
            if line.is_empty() || line.starts_with('#') || line.starts_with('@') {
                continue;
            }
            let mut parts = line.split(',');
            let (Some(t), Some(x), Some(y), Some(k)) =
                (parts.next(), parts.next(), parts.next(), parts.next())
            else {
                self.notes.clear();
                return -1;
            };
            let (Ok(t), Ok(x), Ok(y), Ok(kind)) = (
                t.trim().parse::<f64>(),
                x.trim().parse::<f32>(),
                y.trim().parse::<f32>(),
                k.trim().parse::<u8>(),
            ) else {
                self.notes.clear();
                return -1;
            };
            let end_ms = match parts.next() {
                Some(v) => match v.trim().parse::<f64>() {
                    Ok(v) => v,
                    Err(_) => {
                        self.notes.clear();
                        return -1;
                    }
                },
                None => t,
            };
            let x2 = match parts.next() {
                Some(v) => match v.trim().parse::<f32>() {
                    Ok(v) => v,
                    Err(_) => {
                        self.notes.clear();
                        return -1;
                    }
                },
                None => x,
            };
            let y2 = match parts.next() {
                Some(v) => match v.trim().parse::<f32>() {
                    Ok(v) => v,
                    Err(_) => {
                        self.notes.clear();
                        return -1;
                    }
                },
                None => y,
            };
            let valid = t.is_finite()
                && end_ms.is_finite()
                && x.is_finite()
                && y.is_finite()
                && x2.is_finite()
                && y2.is_finite()
                && t >= 0.0
                && end_ms >= t
                && kind <= KIND_SPINNER
                && self.notes.len() < MAX_OBJECTS;
            if !valid {
                self.notes.clear();
                return -1;
            }
            // y peut porter une colonne mania (0..3): on ne borne pas y a 1.
            self.notes.push(Note {
                time_ms: t,
                end_ms,
                x,
                y,
                x2: x2.clamp(0.0, 1.0),
                y2: y2.clamp(0.0, 1.0),
                kind,
                col: 0,
            });
        }
        self.notes
            .sort_unstable_by(|a, b| a.time_ms.total_cmp(&b.time_ms).then(a.kind.cmp(&b.kind)));
        self.notes.len() as i32
    }

    pub fn reset(&mut self) {
        self.notes.clear();
        self.notes.shrink_to_fit();
        self.next = 0;
        self.score = 0;
        self.combo = 0;
        self.max_combo = 0;
        self.perfect = 0;
        self.good = 0;
        self.ok = 0;
        self.miss = 0;
    }

    pub fn note(&self, index: usize) -> Option<Obj> {
        self.notes.get(index).map(|n| Obj {
            time_ms: n.time_ms,
            end_ms: n.end_ms,
            x: n.x,
            y: n.y,
            x2: n.x2,
            y2: n.y2,
            kind: n.kind,
            col: n.col,
        })
    }

    pub fn len(&self) -> usize {
        self.notes.len()
    }

    pub fn is_empty(&self) -> bool {
        self.notes.is_empty()
    }

    /// Juge une frappe avec l'erreur de timing en ms. Compte toujours l'objet.
    pub fn judge(&mut self, delta_ms: f64) -> i32 {
        let d = delta_ms.abs();
        let kind = if d <= WINDOW_PERFECT {
            JUDGE_PERFECT
        } else if d <= WINDOW_GOOD {
            JUDGE_GOOD
        } else if d <= WINDOW_OK {
            JUDGE_OK
        } else {
            JUDGE_MISS
        };
        self.apply(kind);
        kind
    }

    /// Enregistre un objet manque (sortie de fenetre).
    pub fn miss_note(&mut self) -> i32 {
        self.apply(JUDGE_MISS);
        JUDGE_MISS
    }

    fn apply(&mut self, kind: i32) {
        match kind {
            JUDGE_PERFECT => {
                self.perfect += 1;
                self.combo += 1;
                self.score += 300 * combo_bonus(self.combo) / 100;
            }
            JUDGE_GOOD => {
                self.good += 1;
                self.combo += 1;
                self.score += 100 * combo_bonus(self.combo) / 100;
            }
            JUDGE_OK => {
                self.ok += 1;
                self.combo += 1;
                self.score += 50 * combo_bonus(self.combo) / 100;
            }
            _ => {
                self.miss += 1;
                self.combo = 0;
            }
        }
        if self.combo > self.max_combo {
            self.max_combo = self.combo;
        }
        if self.next < self.notes.len() {
            self.next += 1;
        }
    }

    pub fn stats(&self) -> Stats {
        let total = self.perfect + self.good + self.ok + self.miss;
        let accuracy = if total == 0 {
            1.0
        } else {
            (self.perfect as f64 * 300.0
                + self.good as f64 * 100.0
                + self.ok as f64 * 50.0)
                / (total as f64 * 300.0)
        };
        Stats {
            score: self.score.min(u32::MAX as u64) as u32,
            combo: self.combo,
            max_combo: self.max_combo,
            hit_perfect: self.perfect,
            hit_good: self.good,
            hit_ok: self.ok,
            hit_miss: self.miss,
            accuracy: accuracy as f32,
            progress: if self.notes.is_empty() {
                1.0
            } else {
                total as f32 / self.notes.len() as f32
            },
        }
    }
}

impl Default for Game {
    fn default() -> Self {
        Self::new()
    }
}

#[inline]
fn combo_bonus(combo: u32) -> u64 {
    // Bonus de combo: 100 (=1x) a 200 (=2x), atteint a 100 de combo.
    100 + combo.min(100) as u64
}

// ---------- API C ----------

#[no_mangle]
pub extern "C" fn pb_game_new() -> *mut Game {
    Box::into_raw(Box::new(Game::new()))
}

/// # Safety
/// `game` doit venir de `pb_game_new` et ne pas avoir ete libere.
#[no_mangle]
pub unsafe extern "C" fn pb_game_free(game: *mut Game) {
    if !game.is_null() {
        drop(Box::from_raw(game));
    }
}

/// # Safety
/// `game` valide, `(ptr, len)` une chaine UTF-8 valide.
#[no_mangle]
pub unsafe extern "C" fn pb_game_load(game: *mut Game, ptr: *const u8, len: usize) -> i32 {
    if game.is_null() || (ptr.is_null() && len > 0) {
        return -1;
    }
    if len > 4_000_000 {
        return -1;
    }
    let bytes = if len == 0 { &[] } else { slice::from_raw_parts(ptr, len) };
    match std::str::from_utf8(bytes) {
        Ok(s) => (*game).load(s),
        Err(_) => -1,
    }
}

/// # Safety
/// `game` valide.
#[no_mangle]
pub unsafe extern "C" fn pb_game_len(game: *const Game) -> u32 {
    if game.is_null() {
        return 0;
    }
    (*game).len() as u32
}

/// # Safety
/// `game` valide, `out` non nul et aligne.
#[no_mangle]
pub unsafe extern "C" fn pb_game_object(game: *const Game, index: u32, out: *mut Obj) -> bool {
    if game.is_null() || out.is_null() {
        return false;
    }
    match (*game).note(index as usize) {
        Some(o) => {
            *out = o;
            true
        }
        None => false,
    }
}

/// # Safety
/// `game` valide.
#[no_mangle]
pub unsafe extern "C" fn pb_game_judge(game: *mut Game, delta_ms: f64) -> i32 {
    if game.is_null() || !delta_ms.is_finite() {
        return JUDGE_MISS;
    }
    (*game).judge(delta_ms)
}

/// # Safety
/// `game` valide.
#[no_mangle]
pub unsafe extern "C" fn pb_game_miss(game: *mut Game) -> i32 {
    if game.is_null() {
        return JUDGE_MISS;
    }
    (*game).miss_note()
}

/// # Safety
/// `game` valide, `out` non nul et aligne.
#[no_mangle]
pub unsafe extern "C" fn pb_game_stats(game: *const Game, out: *mut Stats) -> bool {
    if game.is_null() || out.is_null() {
        return false;
    }
    *out = (*game).stats();
    true
}

/// # Safety
/// `game` valide.
#[no_mangle]
pub unsafe extern "C" fn pb_game_reset(game: *mut Game) {
    if !game.is_null() {
        (*game).reset();
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn load_circles_sorted() {
        let mut g = Game::new();
        let n = g.load("# test\n@mode:standard\n@title:Demo\n1000,0.5,0.5,0\n500,0.2,0.8,0\n\n");
        assert_eq!(n, 2);
        let a = g.note(0).unwrap();
        assert_eq!((a.time_ms, a.kind, a.x, a.y), (500.0, 0, 0.2, 0.8));
        assert_eq!(g.note(1).unwrap().time_ms, 1000.0);
    }

    #[test]
    fn load_slider_and_spinner() {
        let mut g = Game::new();
        let n = g.load("1000,0.2,0.3,1,2000,0.8,0.7\n3000,0.5,0.5,2,4000\n");
        assert_eq!(n, 2);
        let s = g.note(0).unwrap();
        assert_eq!(s.kind, KIND_SLIDER);
        assert_eq!((s.time_ms, s.end_ms, s.x2, s.y2), (1000.0, 2000.0, 0.8, 0.7));
        let sp = g.note(1).unwrap();
        assert_eq!(sp.kind, KIND_SPINNER);
        assert_eq!((sp.time_ms, sp.end_ms), (3000.0, 4000.0));
    }

    #[test]
    fn load_mania_columns_keep_x() {
        let mut g = Game::new();
        assert_eq!(g.load("100,3,0,0\n200,0,0,0\n"), 2);
        assert_eq!(g.note(0).unwrap().x, 3.0);
        assert_eq!(g.note(1).unwrap().x, 0.0);
    }

    #[test]
    fn load_rejects_bad_input() {
        let mut g = Game::new();
        assert_eq!(g.load("abc,1,2,0"), -1);
        assert_eq!(g.load("100,0.5,0.5"), -1);
        assert_eq!(g.load("-5,0.5,0.5,0"), -1);
        assert_eq!(g.load("NaN,0.5,0.5,0"), -1);
        assert_eq!(g.load("100,0.5,0.5,9"), -1);
        assert_eq!(g.load("500,0.5,0.5,1,400,0.2,0.2"), -1);
        assert_eq!(g.load("100,0.5,0.5,0,abc"), -1);
        assert_eq!(g.len(), 0);
    }

    #[test]
    fn judgement_windows() {
        let mut g = Game::new();
        assert_eq!(g.judge(10.0), JUDGE_PERFECT);
        assert_eq!(g.judge(-45.0), JUDGE_PERFECT);
        assert_eq!(g.judge(60.0), JUDGE_GOOD);
        assert_eq!(g.judge(120.0), JUDGE_OK);
        assert_eq!(g.judge(500.0), JUDGE_MISS);
        let s = g.stats();
        assert_eq!(s.hit_perfect, 2);
        assert_eq!(s.hit_good, 1);
        assert_eq!(s.hit_ok, 1);
        assert_eq!(s.hit_miss, 1);
        assert_eq!(s.max_combo, 4);
        assert_eq!(s.combo, 0);
    }

    #[test]
    fn combo_and_accuracy() {
        let mut g = Game::new();
        g.load("0,0.5,0.5,0\n500,0.5,0.5,0\n1000,0.5,0.5,0\n");
        g.judge(0.0);
        g.miss_note();
        g.judge(80.0);
        let s = g.stats();
        assert_eq!(s.score, 303 + 101);
        assert_eq!(s.max_combo, 1);
        assert_eq!(s.combo, 1);
        // (300 + 0 + 100) / 900
        assert!((s.accuracy - 400.0 / 900.0).abs() < 1e-5);
        assert!((s.progress - 1.0).abs() < 1e-6);
    }
}
