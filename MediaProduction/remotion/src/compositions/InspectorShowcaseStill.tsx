import React from "react";
import { AbsoluteFill, Img, staticFile } from "remotion";
import { LOCAL_FONT_FACES_CSS } from "../fonts";
import type { InspectorShowcaseStillProps } from "../launchTypes";

export const InspectorShowcaseStill: React.FC<InspectorShowcaseStillProps> = (props) => {
  return (
    <AbsoluteFill
      style={{
        background: "linear-gradient(145deg, #090E18 0%, #0F172A 55%, #090E18 100%)",
        fontFamily: "'Inter', sans-serif",
        color: "#F8FAFC",
      }}
    >
      <style>{LOCAL_FONT_FACES_CSS}</style>

      {/* Top Header Bar */}
      <div
        style={{
          position: "absolute",
          top: 34,
          left: 48,
          right: 48,
          display: "flex",
          justifyContent: "space-between",
          alignItems: "center",
        }}
      >
        <div>
          <div
            style={{
              fontSize: 38,
              fontWeight: 700,
              lineHeight: 1.15,
              letterSpacing: "-0.01em",
              color: "#FFFFFF",
            }}
          >
            {props.title}
          </div>
          <div
            style={{
              fontSize: 20,
              fontWeight: 400,
              color: "#94A3B8",
              marginTop: 4,
            }}
          >
            {props.subtitle}
          </div>
        </div>

        <div
          style={{
            backgroundColor: "rgba(56, 189, 248, 0.14)",
            border: "1px solid rgba(56, 189, 248, 0.45)",
            borderRadius: 999,
            padding: "8px 20px",
            fontFamily: "'JetBrains Mono', monospace",
            fontSize: 18,
            fontWeight: 600,
            color: "#7DD3FC",
          }}
        >
          {props.unityBadge}
        </div>
      </div>

      {/* 3-Column Inspector Grid */}
      <div
        style={{
          position: "absolute",
          top: 124,
          left: 48,
          right: 48,
          bottom: 54,
          display: "flex",
          gap: 28,
        }}
      >
        {props.columns.slice(0, 3).map((col) => (
          <div
            key={col.title}
            style={{
              flex: 1,
              backgroundColor: "rgba(15, 23, 42, 0.92)",
              border: `2px solid ${col.accentColor}73`,
              borderRadius: 18,
              overflow: "hidden",
              display: "flex",
              flexDirection: "column",
              boxShadow: "0 18px 44px rgba(0, 0, 0, 0.50)",
            }}
          >
            {/* Column Header */}
            <div
              style={{
                padding: "16px 22px",
                backgroundColor: "rgba(15, 23, 42, 0.98)",
                borderBottom: "1px solid rgba(148, 163, 184, 0.22)",
              }}
            >
              <div
                style={{
                  fontFamily: "'JetBrains Mono', monospace",
                  fontSize: 14,
                  fontWeight: 700,
                  color: col.accentColor,
                  letterSpacing: "0.06em",
                  marginBottom: 4,
                }}
              >
                {col.badge}
              </div>
              <div
                style={{
                  fontSize: 25,
                  fontWeight: 700,
                  color: "#FFFFFF",
                  lineHeight: 1.2,
                }}
              >
                {col.title}
              </div>
              <div
                style={{
                  fontSize: 16,
                  fontWeight: 400,
                  color: "#94A3B8",
                  marginTop: 4,
                }}
              >
                {col.subtitle}
              </div>
            </div>

            {/* Real Unity Inspector Capture */}
            <div
              style={{
                flex: 1,
                backgroundColor: "#282828",
                padding: 12,
                display: "flex",
                alignItems: "flex-start",
                justifyContent: "center",
                overflow: "hidden",
              }}
            >
              {col.imagePublicPath ? (
                <Img
                  src={staticFile(col.imagePublicPath)}
                  style={{
                    width: "100%",
                    height: "100%",
                    objectFit: "contain",
                    objectPosition: "top center",
                    borderRadius: 8,
                  }}
                />
              ) : null}
            </div>
          </div>
        ))}
      </div>

      {/* Subtle Footer */}
      <div
        style={{
          position: "absolute",
          bottom: 16,
          left: 48,
          right: 48,
          display: "flex",
          justifyContent: "space-between",
          fontFamily: "'JetBrains Mono', monospace",
          fontSize: 15,
          color: "#64748B",
        }}
      >
        <span>Real Unity 6 Custom Inspectors · Zero reflection, Undo/Redo & Prefab Mode ready</span>
        <span>github.com/TonyZub/NavMesh2D</span>
      </div>
    </AbsoluteFill>
  );
};
