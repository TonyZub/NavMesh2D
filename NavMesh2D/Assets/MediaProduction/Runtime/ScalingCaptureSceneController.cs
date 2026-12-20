// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Visual stress-capture controller spawning 360+ live Scheduled NavigationAgent2D spirits at 60 FPS.

using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.MediaProduction.Runtime
{
    /// <summary>
    /// Spawns hundreds of lightweight <see cref="NavigationAgent2D"/> + <see cref="KinematicSurfaceAdapter2D"/>
    /// agents (no <see cref="Rigidbody2D"/>) on multi-tier terraces in <c>ScalingCapture.unity</c> running
    /// in <see cref="PathExecutionMode.Scheduled"/> so the scaling segment demonstrates real live agent flow.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScalingCaptureSceneController : MonoBehaviour
    {
        private static readonly Color[] SpiritPalette = new Color[]
        {
            new Color(0.24f, 0.88f, 1.00f, 0.96f),
            new Color(0.22f, 0.96f, 0.62f, 0.96f),
            new Color(1.00f, 0.78f, 0.24f, 0.96f),
            new Color(0.84f, 0.46f, 1.00f, 0.96f)
        };

        private static readonly float[] TierTopYs = new float[]
        {
            -2.40f,
            0.20f,
            2.80f,
            5.40f
        };

        private struct SwarmAgentSlot
        {
            public NavigationAgent2D Agent;
            public SpriteRenderer BodyRenderer;
            public int TierIndex;
            public bool HeadingRight;
            public float NextRepathTime;
        }

        [Header("Scene References")]
        [SerializeField] private NavigationWorld2D _world;
        [SerializeField] private NavigationAgentType2D _agentType;
        [SerializeField] private Sprite _spiritBodySprite;
        [SerializeField] private Sprite _spiritGlowSprite;

        [Header("Swarm Parameters")]
        [Range(50, 600)]
        [SerializeField] private int _agentCount = 360;
        [SerializeField] private float _tierHalfSpanX = 13.2f;
        [SerializeField] private float _minMoveSpeed = 3.2f;
        [SerializeField] private float _maxMoveSpeed = 5.6f;

        private readonly List<SwarmAgentSlot> _slots = new List<SwarmAgentSlot>(400);
        private Material _unlitSpriteMaterial;

        /// <summary>Total active live <see cref="NavigationAgent2D"/> instances spawned.</summary>
        public int ActiveAgentCount => _slots.Count;

        /// <summary>
        /// Configures serialized references when building <c>ScalingCapture.unity</c>.
        /// </summary>
        public void Configure(
            NavigationWorld2D world,
            NavigationAgentType2D agentType,
            Sprite spiritBodySprite,
            Sprite spiritGlowSprite,
            int agentCount = 360)
        {
            _world = world;
            _agentType = agentType;
            _spiritBodySprite = spiritBodySprite;
            _spiritGlowSprite = spiritGlowSprite;
            _agentCount = Mathf.Clamp(agentCount, 50, 600);
        }

        private void Start()
        {
            if (_world == null)
            {
                _world = FindFirstObjectByType<NavigationWorld2D>();
            }

            if (_world == null || _agentType == null)
            {
                return;
            }

            _unlitSpriteMaterial = new Material(Shader.Find("Sprites/Default"));
            SpawnSwarmAgents();
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _slots.Count; i++)
            {
                SwarmAgentSlot slot = _slots[i];
                if (slot.Agent == null)
                {
                    continue;
                }

                bool reached = slot.Agent.HasPath && slot.Agent.RemainingDistance <= 0.45f;
                if (reached || now >= slot.NextRepathTime)
                {
                    slot.HeadingRight = !slot.HeadingRight;
                    float targetX = slot.HeadingRight ? _tierHalfSpanX : -_tierHalfSpanX;
                    float tierY = TierTopYs[slot.TierIndex];
                    slot.Agent.SetDestination(new Vector2(targetX, tierY));
                    slot.NextRepathTime = now + 5.5f + ((i % 7) * 0.35f);
                    if (slot.BodyRenderer != null)
                    {
                        slot.BodyRenderer.flipX = !slot.HeadingRight;
                    }

                    _slots[i] = slot;
                }
            }
        }

        private void OnDestroy()
        {
            if (_unlitSpriteMaterial != null)
            {
                Destroy(_unlitSpriteMaterial);
                _unlitSpriteMaterial = null;
            }
        }

        private void SpawnSwarmAgents()
        {
            _slots.Clear();
            GameObject container = new GameObject("LiveSwarmAgents");
            container.transform.SetParent(transform, false);

            System.Random rng = new System.Random(20260065);
            for (int i = 0; i < _agentCount; i++)
            {
                int tierIndex = i % TierTopYs.Length;
                float tierY = TierTopYs[tierIndex];
                float startX = Mathf.Lerp(-_tierHalfSpanX, _tierHalfSpanX, (float)rng.NextDouble());
                bool headingRight = (i & 1) == 0;
                float speed = Mathf.Lerp(_minMoveSpeed, _maxMoveSpeed, (float)rng.NextDouble());
                Color tint = SpiritPalette[tierIndex % SpiritPalette.Length];

                GameObject go = new GameObject("SwarmSpirit_" + i);
                go.transform.SetParent(container.transform, false);
                go.transform.position = new Vector3(startX, tierY, 0f);
                go.transform.localScale = new Vector3(0.62f, 0.62f, 1f);

                SpriteRenderer bodySr = CreateSpriteChild(go.transform, "Body", _spiritBodySprite, tint, 20 + (i % 5));
                bodySr.flipX = !headingRight;
                if (_spiritGlowSprite != null)
                {
                    CreateSpriteChild(go.transform, "Glow", _spiritGlowSprite, Color.white, 26 + (i % 5));
                }

                KinematicSurfaceAdapter2D adapter = go.AddComponent<KinematicSurfaceAdapter2D>();
                adapter.MoveSpeed = speed;

                NavigationAgent2D agent = go.AddComponent<NavigationAgent2D>();
                agent.World = _world;
                agent.AgentType = _agentType;

                float targetX = headingRight ? _tierHalfSpanX : -_tierHalfSpanX;
                agent.SetDestination(new Vector2(targetX, tierY));

                _slots.Add(new SwarmAgentSlot
                {
                    Agent = agent,
                    BodyRenderer = bodySr,
                    TierIndex = tierIndex,
                    HeadingRight = headingRight,
                    NextRepathTime = Time.time + 3.0f + ((float)rng.NextDouble() * 4.0f)
                });
            }
        }

        private SpriteRenderer CreateSpriteChild(
            Transform parent,
            string childName,
            Sprite sprite,
            Color tint,
            int sortingOrder)
        {
            GameObject child = new GameObject(childName);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = new Vector3(0f, 0.48f, 0f);

            SpriteRenderer sr = child.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingOrder = sortingOrder;
            sr.sharedMaterial = _unlitSpriteMaterial;
            return sr;
        }
    }
}
