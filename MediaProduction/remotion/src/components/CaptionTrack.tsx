import React from "react";
import { interpolate, useCurrentFrame } from "remotion";
import type { LaunchCaptionRenderProp } from "../launchTypes";

export const CaptionTrack: React.FC<{ captions: LaunchCaptionRenderProp[] }> = ({ captions }) => {
  const frame = useCurrentFrame();
  const active = captions.find((c) => frame >= c.startFrame && frame < c.endFrame);
  if (!active) {
    return null;
  }

  const localFrame = frame - active.startFrame;
  const remaining = active.endFrame - frame;
  const fadeIn = interpolate(localFrame, [0, 5], [0, 1], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });
  const fadeOut = interpolate(remaining, [0, 5], [0, 1], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });
  const opacity = Math.min(fadeIn, fadeOut);

  const isTop = active.position === "top";
  const lines = active.lines.length > 0 ? active.lines.slice(0, 2) : [active.text];

  return (
    <div
      style={{
        position: "absolute",
        left: 80,
        right: 80,
        ...(isTop ? { top: 64 } : { bottom: 60 }),
        display: "flex",
        justifyContent: "center",
        opacity,
        pointerEvents: "none",
      }}
    >
      <div
        style={{
          maxWidth: 1620,
          backgroundColor: "rgba(9, 14, 24, 0.90)",
          border: "2px solid rgba(248, 250, 252, 0.22)",
          borderRadius: 16,
          padding: "20px 38px",
          textAlign: "center",
          boxShadow: "0 12px 34px rgba(0, 0, 0, 0.55)",
        }}
      >
        {lines.map((line, idx) => (
          <div
            key={idx}
            style={{
              fontFamily: "'Inter', sans-serif",
              fontSize: 44,
              fontWeight: 600,
              lineHeight: 1.26,
              color: "#F8FAFC",
            }}
          >
            {line}
          </div>
        ))}
      </div>
    </div>
  );
};
