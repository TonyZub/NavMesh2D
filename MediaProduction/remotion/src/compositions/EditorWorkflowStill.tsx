import React from "react";
import { AbsoluteFill, Img, staticFile } from "remotion";
import { LOCAL_FONT_FACES_CSS } from "../fonts";
import type { EditorWorkflowStillProps } from "../launchTypes";

export const EditorWorkflowStill: React.FC<EditorWorkflowStillProps> = (props) => {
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
          top: 28,
          left: 44,
          right: 44,
          display: "flex",
          justifyContent: "space-between",
          alignItems: "center",
        }}
      >
        <div>
          <div
            style={{
              fontSize: 36,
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
              fontSize: 19,
              fontWeight: 400,
              color: "#94A3B8",
              marginTop: 3,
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
            fontSize: 17,
            fontWeight: 600,
            color: "#7DD3FC",
          }}
        >
          {props.unityBadge}
        </div>
      </div>

      {/* Main Content Grid: Left (1260px: Scene View + Navigation 2D Window) + Right (548px: Full-height Surface Inspector) */}
      <div
        style={{
          position: "absolute",
          top: 112,
          left: 44,
          right: 44,
          bottom: 48,
          display: "flex",
          gap: 24,
        }}
      >
        {/* Left Column: Baked Scene View (top) + Navigation 2D Window & Workflow Highlights (bottom) */}
        <div
          style={{
            width: 1260,
            display: "flex",
            flexDirection: "column",
            gap: 18,
          }}
        >
          {/* Scene View Frame */}
          <div
            style={{
              height: 616,
              backgroundColor: "rgba(15, 23, 42, 0.92)",
              border: "2px solid rgba(56, 189, 248, 0.50)",
              borderRadius: 16,
              overflow: "hidden",
              display: "flex",
              flexDirection: "column",
              boxShadow: "0 18px 44px rgba(0, 0, 0, 0.50)",
            }}
          >
            {/* Window Header Bar */}
            <div
              style={{
                height: 44,
                backgroundColor: "rgba(15, 23, 42, 0.98)",
                borderBottom: "1px solid rgba(148, 163, 184, 0.22)",
                padding: "0 20px",
                display: "flex",
                justifyContent: "space-between",
                alignItems: "center",
              }}
            >
              <div
                style={{
                  fontFamily: "'JetBrains Mono', monospace",
                  fontSize: 16,
                  fontWeight: 600,
                  color: "#7DD3FC",
                }}
              >
                {props.sceneCaption}
              </div>

              <div style={{ display: "flex", gap: 10 }}>
                <span
                  style={{
                    fontFamily: "'JetBrains Mono', monospace",
                    fontSize: 13,
                    color: "#6EE7B7",
                    backgroundColor: "rgba(16, 185, 129, 0.16)",
                    padding: "3px 10px",
                    borderRadius: 6,
                  }}
                >
                  Walkable
                </span>
                <span
                  style={{
                    fontFamily: "'JetBrains Mono', monospace",
                    fontSize: 13,
                    color: "#F0ABFC",
                    backgroundColor: "rgba(217, 70, 239, 0.16)",
                    padding: "3px 10px",
                    borderRadius: 6,
                  }}
                >
                  Wall / Ceiling
                </span>
                <span
                  style={{
                    fontFamily: "'JetBrains Mono', monospace",
                    fontSize: 13,
                    color: "#7DD3FC",
                    backgroundColor: "rgba(56, 189, 248, 0.16)",
                    padding: "3px 10px",
                    borderRadius: 6,
                  }}
                >
                  Jump Links
                </span>
              </div>
            </div>

            {/* Scene Graph 16:9 Image */}
            <div
              style={{
                flex: 1,
                backgroundColor: "#060B14",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
                overflow: "hidden",
              }}
            >
              {props.sceneGraphPublicPath ? (
                <Img
                  src={staticFile(props.sceneGraphPublicPath)}
                  style={{
                    width: "100%",
                    height: "100%",
                    objectFit: "cover",
                  }}
                />
              ) : null}
            </div>
          </div>

          {/* Bottom Row under Scene View: Navigation 2D Window (wide landscape 540x188) + Compact Workflow Summary */}
          <div style={{ flex: 1, display: "flex", gap: 18 }}>
            {/* Navigation 2D Window Card */}
            <div
              style={{
                width: 790,
                backgroundColor: "rgba(15, 23, 42, 0.92)",
                border: "2px solid rgba(52, 211, 153, 0.45)",
                borderRadius: 16,
                overflow: "hidden",
                display: "flex",
                flexDirection: "column",
                boxShadow: "0 16px 38px rgba(0, 0, 0, 0.48)",
              }}
            >
              <div
                style={{
                  height: 40,
                  padding: "0 18px",
                  backgroundColor: "rgba(15, 23, 42, 0.98)",
                  borderBottom: "1px solid rgba(148, 163, 184, 0.22)",
                  display: "flex",
                  justifyContent: "space-between",
                  alignItems: "center",
                }}
              >
                <span
                  style={{
                    fontFamily: "'JetBrains Mono', monospace",
                    fontSize: 14,
                    fontWeight: 700,
                    color: "#6EE7B7",
                    letterSpacing: "0.05em",
                  }}
                >
                  WINDOW → AI → NAVIGATION 2D
                </span>
                <span style={{ fontSize: 14, fontWeight: 600, color: "#CBD5E1" }}>
                  Surfaces & Baking
                </span>
              </div>

              <div
                style={{
                  flex: 1,
                  backgroundColor: "#282828",
                  padding: 8,
                  display: "flex",
                  alignItems: "center",
                  justifyContent: "center",
                  overflow: "hidden",
                }}
              >
                {props.navigationWindowPublicPath ? (
                  <Img
                    src={staticFile(props.navigationWindowPublicPath)}
                    style={{
                      width: "100%",
                      height: "100%",
                      objectFit: "contain",
                      borderRadius: 6,
                    }}
                  />
                ) : null}
              </div>
            </div>

            {/* Workflow Highlights Stack */}
            <div style={{ flex: 1, display: "flex", flexDirection: "column", gap: 10 }}>
              {[
                {
                  badge: "01 · MULTI-AGENT BAKE",
                  desc: "4 agent profiles compiled into one compact asset with slope & clearance checks",
                  accent: "#38BDF8",
                },
                {
                  badge: "02 · 6 SCENE GIZMO MODES",
                  desc: "Geometry, Walkability, Clearance, Graph, Links & Runtime live overlays",
                  accent: "#34D399",
                },
                {
                  badge: "03 · BUILT-IN DIAGNOSTICS",
                  desc: "One-click Validate, stale-bake detection & dynamic island bridge inspection",
                  accent: "#FBBF24",
                },
              ].map((item) => (
                <div
                  key={item.badge}
                  style={{
                    flex: 1,
                    backgroundColor: "rgba(15, 23, 42, 0.88)",
                    border: "1px solid rgba(148, 163, 184, 0.25)",
                    borderRadius: 12,
                    padding: "10px 16px",
                    display: "flex",
                    flexDirection: "column",
                    justifyContent: "center",
                  }}
                >
                  <div
                    style={{
                      fontFamily: "'JetBrains Mono', monospace",
                      fontSize: 13,
                      fontWeight: 700,
                      color: item.accent,
                      letterSpacing: "0.05em",
                      marginBottom: 3,
                    }}
                  >
                    {item.badge}
                  </div>
                  <div style={{ fontSize: 14, lineHeight: 1.3, color: "#CBD5E1" }}>
                    {item.desc}
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>

        {/* Right Column: Full-Height NavigationSurface2D Custom Inspector (540x1039) */}
        <div
          style={{
            flex: 1,
            backgroundColor: "rgba(15, 23, 42, 0.92)",
            border: "2px solid rgba(56, 189, 248, 0.50)",
            borderRadius: 16,
            overflow: "hidden",
            display: "flex",
            flexDirection: "column",
            boxShadow: "0 18px 44px rgba(0, 0, 0, 0.50)",
          }}
        >
          <div
            style={{
              padding: "12px 18px",
              backgroundColor: "rgba(15, 23, 42, 0.98)",
              borderBottom: "1px solid rgba(148, 163, 184, 0.22)",
            }}
          >
            <div
              style={{
                fontFamily: "'JetBrains Mono', monospace",
                fontSize: 13,
                fontWeight: 700,
                color: "#7DD3FC",
                letterSpacing: "0.05em",
              }}
            >
              CUSTOM INSPECTOR · BAKE / CLEAR / VALIDATE
            </div>
            <div style={{ fontSize: 21, fontWeight: 700, color: "#FFFFFF", marginTop: 2 }}>
              NavigationSurface2D
            </div>
          </div>

          <div
            style={{
              flex: 1,
              backgroundColor: "#282828",
              padding: 10,
              display: "flex",
              alignItems: "center",
              justifyContent: "center",
              overflow: "hidden",
            }}
          >
            {props.surfaceInspectorPublicPath ? (
              <Img
                src={staticFile(props.surfaceInspectorPublicPath)}
                style={{
                  width: "100%",
                  height: "100%",
                  objectFit: "contain",
                  borderRadius: 6,
                }}
              />
            ) : null}
          </div>
        </div>
      </div>

      {/* Subtle Footer */}
      <div
        style={{
          position: "absolute",
          bottom: 14,
          left: 44,
          right: 44,
          display: "flex",
          justifyContent: "space-between",
          fontFamily: "'JetBrains Mono', monospace",
          fontSize: 15,
          color: "#64748B",
        }}
      >
        <span>Real Unity 6 Editor captures · InteractiveShowcase.unity</span>
        <span>github.com/TonyZub/NavMesh2D</span>
      </div>
    </AbsoluteFill>
  );
};
