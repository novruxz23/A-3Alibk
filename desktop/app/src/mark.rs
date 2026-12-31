//! The app's logo (A<3A), used for the window, tray, toast and .exe icons.

const LOGO: &[u8] = include_bytes!("logo-256.rgba"); // 256×256 straight-alpha RGBA
const SIDE: usize = 256;

/// Renders the logo as straight-alpha RGBA, row by row, `size`×`size`.
pub fn render(size: usize) -> Vec<u8> {
    let mut out = Vec::with_capacity(size * size * 4);
    for y in 0..size {
        let (top, bottom) = (y * SIDE / size, ((y + 1) * SIDE / size).max(y * SIDE / size + 1));
        for x in 0..size {
            let (left, right) = (x * SIDE / size, ((x + 1) * SIDE / size).max(x * SIDE / size + 1));
            // Average the covered pixels, weighted by alpha.
            let (mut rgb, mut alpha, mut n) = ([0u64; 3], 0u64, 0u64);
            for sy in top..bottom.min(SIDE) {
                for sx in left..right.min(SIDE) {
                    let p = &LOGO[(sy * SIDE + sx) * 4..][..4];
                    for c in 0..3 {
                        rgb[c] += u64::from(p[c]) * u64::from(p[3]);
                    }
                    alpha += u64::from(p[3]);
                    n += 1;
                }
            }
            for c in rgb {
                out.push((c / alpha.max(1)) as u8);
            }
            out.push((alpha / n.max(1)) as u8);
        }
    }
    out
}
