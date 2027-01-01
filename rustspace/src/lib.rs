use std::slice;

// Preserve island order. A heavy island always gets its own claim.
fn plan(weights: &[u32], ends: &mut [u32]) -> usize {
    let mut count = 0;
    let mut sum = 0_u64;
    for (i, &weight) in weights.iter().enumerate() {
        let cost = u64::from(weight.max(1));
        if sum != 0 && sum + cost > 24 {
            ends[count] = i as u32;
            count += 1;
            sum = 0;
        }
        sum += cost;
    }
    if sum != 0 {
        ends[count] = weights.len() as u32;
        count += 1;
    }
    count
}

/// Returns the number of exclusive ends, or zero on invalid sizes.
///
/// # Safety
/// For a nonempty call, both pointers must address aligned, disjoint arrays
/// of len initialized u32 values. The output must be exclusively writable
/// and the input immutable until return. No pointers are retained.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn rustspace_plan_v1(weights: *const u32, ends: *mut u32, len: u32) -> u32 {
    if len == 0 || len as usize > isize::MAX as usize / 4
        || weights.is_null() || ends.is_null() || !weights.is_aligned() || !ends.is_aligned()
    {
        return 0;
    }
    // SAFETY: caller provides two separate pinned arrays for the call.
    let (input, output) = unsafe {
        (slice::from_raw_parts(weights, len as usize),
         slice::from_raw_parts_mut(ends, len as usize))
    };
    plan(input, output) as u32
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn edges() {
        let mut ends = [0; 6];
        assert_eq!(plan(&[], &mut ends), 0);
        assert_eq!(plan(&[12, 12, 1, u32::MAX, 0, 23], &mut ends), 4);
        assert_eq!(&ends[..4], &[2, 3, 4, 6]);
    }
}
