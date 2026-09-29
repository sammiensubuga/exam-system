// Pure debounce logic for face-presence checks. No DOM, no camera, no network.
// Call recordCheck(faceCount) once per detection tick; it returns an event to
// raise, or null if nothing has crossed a threshold yet.
//
// This is deliberately separate from the code that reads the camera, so the
// counting rules themselves can be checked by hand against a sequence of
// plain numbers, the same way SeverityService was checked with plain events.
function createProctorMonitor(options) {
    options = options || {};
    var consecutiveNoFaceNeeded = options.consecutiveNoFaceNeeded || 3; // ~3 checks * 1.5s = ~4.5s
    var consecutiveMultipleNeeded = options.consecutiveMultipleNeeded || 2;

    var noFaceStreak = 0;
    var multipleStreak = 0;
    var noFaceAlreadyFlagged = false;
    var multipleAlreadyFlagged = false;

    return {
        // faceCount is how many faces the latest detection run found: 0, 1, or more.
        // Returns 'NoFace', 'MultipleFaces', or null.
        recordCheck: function (faceCount) {
            if (faceCount === 0) {
                noFaceStreak++;
                multipleStreak = 0;
                multipleAlreadyFlagged = false;

                if (noFaceStreak >= consecutiveNoFaceNeeded && !noFaceAlreadyFlagged) {
                    noFaceAlreadyFlagged = true;
                    return 'NoFace';
                }
                return null;
            }

            if (faceCount >= 2) {
                multipleStreak++;
                noFaceStreak = 0;
                noFaceAlreadyFlagged = false;

                if (multipleStreak >= consecutiveMultipleNeeded && !multipleAlreadyFlagged) {
                    multipleAlreadyFlagged = true;
                    return 'MultipleFaces';
                }
                return null;
            }

            // Exactly one face: a real reset. Whatever streak was building stops here.
            noFaceStreak = 0;
            multipleStreak = 0;
            noFaceAlreadyFlagged = false;
            multipleAlreadyFlagged = false;
            return null;
        }
    };
}

if (typeof module !== 'undefined' && module.exports) {
    module.exports = { createProctorMonitor: createProctorMonitor };
}