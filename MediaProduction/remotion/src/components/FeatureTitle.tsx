import React from "react";
import { interpolate, useCurrentFrame } from "remotion";

export const FeatureTitle: React.FC<{
  title: string;
  speedLabel?: string;
  isHook?: boolean;
}> = ({ title, speedLabel, isHook = false }) => {
  const frame = useCurrentFrame();
  const opacity = interpolate(frame, [0, 8], [0, 1], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });
  const translateY = interpolate(frame, [0, 8], [-10, 0], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });

  return (
    <div
      style={{
        position: "absolute",
        top: 56,
        left: 80,
        display: "flex",
        alignItems: "center",
        gap: 16,
        opacity,
        transform: `translateY(${translateY}px)`,
      }}
    >
      <div
        style={{
          backgroundColor: "rgba(9, 14, 24, 0.86)",
          border: "2px solid rgba(56, 189, 248, 0.50)",
          borderRadius: 14,
          padding: isHook ? "18px 30px" : "14px 26px",
          boxShadow: "0 10px 28px rgba(0, 0, 0, 0.45)",
        }}
      >
        <div
          style={{
            fontFamily: "'Inter', sans-serif",
            fontSize: isHook ? 54 : 46,
            fontWeight: 700,
            lineHeight: 1.15,
            letterSpacing: "-0.01em",
            color: "#FFFFFF",
          }}
        >
          {title}
        </div>
      </div>

      {speedLabel ? (
        <div
          style={{
            backgroundColor: "rgba(245, 158, 11, 0.92)",
            color: "#090E18",
            fontFamily: "'JetBrains Mono', monospace",
            fontSize: 22,
            fontWeight: 700,
            padding: "10px 18px",
            borderRadius: 10,
            letterSpacing: "0.04em",
            textTransform: "uppercase",
          }}
        >
          {speedLabel}
        </div>
      ) : null}
    </div>
  );
};
