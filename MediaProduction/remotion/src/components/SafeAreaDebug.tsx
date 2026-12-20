import React from "react";
import { AbsoluteFill } from "remotion";

/**
 * Preview-only safe-area guide overlay (80px horizontal, 60px top/bottom).
 * Excluded from production renders unless explicitly enabled in Studio preview.
 */
export const SafeAreaDebug: React.FC = () => {
  return (
    <AbsoluteFill style={{ pointerEvents: "none" }}>
      <div
        style={{
          position: "absolute",
          top: 60,
          bottom: 60,
          left: 80,
          right: 80,
          border: "2px dashed rgba(250, 204, 21, 0.7)",
        }}
      />
    </AbsoluteFill>
  );
};
