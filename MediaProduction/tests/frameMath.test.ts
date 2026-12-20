import { describe, expect, it } from "vitest";
import {
  convertDurationFrames,
  convertFrameIndex,
  formatSrtTimestamp,
  framesToMilliseconds,
  parseFractionRate,
  secondsToFrames,
  validateHalfOpenFrameRange,
} from "../src/timeline/frameMath.js";

describe("frameMath (60 -> 30 fps & timeline helpers)", () => {
  it("converts integer frame indices accurately from 60 fps to 30 fps", () => {
    expect(convertFrameIndex(0, 60, 30)).toBe(0);
    expect(convertFrameIndex(1, 60, 30)).toBe(0);
    expect(convertFrameIndex(2, 60, 30)).toBe(1);
    expect(convertFrameIndex(60, 60, 30)).toBe(30);
    expect(convertFrameIndex(180, 60, 30)).toBe(90);
    expect(convertFrameIndex(599, 60, 30)).toBe(299);
  });

  it("converts clip frame durations cleanly across frame rates", () => {
    expect(convertDurationFrames(180, 60, 30)).toBe(90);
    expect(convertDurationFrames(600, 60, 30)).toBe(300);
    expect(convertDurationFrames(180, 60, 15)).toBe(45);
    expect(convertDurationFrames(90, 30, 30)).toBe(90);
  });

  it("rejects negative or non-integer frames and invalid fps", () => {
    expect(() => convertFrameIndex(-1, 60, 30)).toThrow(RangeError);
    expect(() => convertFrameIndex(1.5, 60, 30)).toThrow(RangeError);
    expect(() => convertFrameIndex(10, 0, 30)).toThrow(RangeError);
    expect(() => convertDurationFrames(-5, 60, 30)).toThrow(RangeError);
    expect(() => secondsToFrames(-1, 30)).toThrow(RangeError);
  });

  it("formats SRT timestamps deterministically from integer frames", () => {
    expect(framesToMilliseconds(45, 30)).toBe(1500);
    expect(formatSrtTimestamp(0, 30)).toBe("00:00:00,000");
    expect(formatSrtTimestamp(45, 30)).toBe("00:00:01,500");
    expect(formatSrtTimestamp(1740, 30)).toBe("00:00:58,000");
    expect(formatSrtTimestamp(30 * 3661, 30)).toBe("01:01:01,000");
  });

  it("parses ffprobe rational frame rates", () => {
    expect(parseFractionRate("30/1")).toBe(30);
    expect(parseFractionRate("60/1")).toBe(60);
    expect(parseFractionRate("60000/1001")).toBeCloseTo(59.94006, 4);
    expect(parseFractionRate("0/0")).toBeNull();
    expect(parseFractionRate(undefined)).toBeNull();
  });

  it("validates half-open [startFrame, endFrame) intervals", () => {
    expect(validateHalfOpenFrameRange(0, 90, 90).ok).toBe(true);
    expect(validateHalfOpenFrameRange(30, 60, 90).ok).toBe(true);
    expect(validateHalfOpenFrameRange(30, 30, 90).ok).toBe(false);
    expect(validateHalfOpenFrameRange(-1, 10, 90).ok).toBe(false);
    expect(validateHalfOpenFrameRange(0, 91, 90).ok).toBe(false);
  });
});
