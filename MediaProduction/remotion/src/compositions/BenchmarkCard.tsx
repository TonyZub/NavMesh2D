import React from "react";
import type { BenchmarkCardProps } from "../types";

export const BenchmarkCard: React.FC<{ data: BenchmarkCardProps }> = ({ data }) => {
  return (
    <div
      style={{
        width: 780,
        backgroundColor: "rgba(11, 16, 28, 0.90)",
        border: "2px solid rgba(56, 189, 248, 0.55)",
        borderRadius: 16,
        padding: "24px 28px",
        color: "#F8FAFC",
        boxShadow: "0 16px 40px rgba(0, 0, 0, 0.45)",
      }}
    >
      <div
        style={{
          fontFamily: "'Inter', sans-serif",
          fontSize: 22,
          fontWeight: 700,
          letterSpacing: "0.06em",
          textTransform: "uppercase",
          color: "#38BDF8",
          marginBottom: 12,
        }}
      >
        {data.heading}
      </div>

      {data.verified ? (
        <>
          <div
            style={{
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: 30,
              fontWeight: 700,
              lineHeight: 1.25,
              color: "#FFFFFF",
              marginBottom: 10,
              whiteSpace: "nowrap",
            }}
          >
            {data.primaryMetric}
          </div>
          <div
            style={{
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: 23,
              fontWeight: 600,
              lineHeight: 1.3,
              color: "#A7F3D0",
              marginBottom: 14,
              whiteSpace: "nowrap",
            }}
          >
            {data.secondaryMetric}
          </div>
          <div
            style={{
              fontFamily: "'Inter', sans-serif",
              fontSize: 20,
              fontWeight: 400,
              lineHeight: 1.35,
              color: "#CBD5E1",
              marginBottom: 6,
            }}
          >
            {data.environment}
          </div>
          <div
            style={{
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: 17,
              fontWeight: 400,
              color: "#94A3B8",
            }}
          >
            {data.sourceNote}
          </div>
        </>
      ) : (
        <div
          style={{
            fontFamily: "'Inter', sans-serif",
            fontSize: 26,
            fontWeight: 600,
            color: "#FDE68A",
          }}
        >
          Verified benchmark evidence not attached — metrics omitted.
        </div>
      )}
    </div>
  );
};
