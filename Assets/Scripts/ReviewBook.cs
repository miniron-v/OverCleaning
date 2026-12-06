using System;
using System.Collections.Generic;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 판이 끝난 뒤 손님이 남기는 리뷰의 재료와 규칙. 별점은 남은 지저분함의 점수로 매기고,
    /// 내용은 별점의 첫마디에 눈에 띄게 남은 것들에 대한 한마디를 잇는다.
    ///
    /// 남은 지저분함은 종류 이름과 개수의 목록으로 받는다. 새로운 종류(예: 제자리를 벗어난 물건)는
    /// 판이 그 이름으로 개수를 넘겨 주고 여기 규칙만 더하면 된다.
    /// </summary>
    [CreateAssetMenu(menuName = "OverCleaning/Review Book", fileName = "ReviewBook")]
    public sealed class ReviewBook : ScriptableObject
    {
        [Serializable]
        public struct Reviewer
        {
            public string Nickname;
            public Texture2D Portrait;
        }

        [Serializable]
        private struct LeftoverRule
        {
            [Tooltip("남은 지저분함의 종류. Dust(바닥 먼지), Fur:캐릭터 이름(부딪쳐 흩어진 털), " +
                     "Clump(쓸어 모으기만 한 먼지), Grime:Floor(바닥 얼룩), Grime:Window(창문 얼룩).")]
            public string Kind;
            [Tooltip("하나당 지저분함 점수. 먼지 한 톨이 1이다.")]
            [Min(0)] public int Weight;
            [Tooltip("이만큼 남아야 리뷰에서 언급한다.")]
            [Min(1)] public int MinCount;
            [Tooltip("언급할 때 이 중 하나를 고른다.")]
            [TextArea] public string[] Lines;
        }

        [Serializable]
        private struct StarLines
        {
            [TextArea] public string[] Lines;
        }

        [SerializeField] private Reviewer[] _reviewers = new Reviewer[0];

        [Tooltip("종류별 점수와 한마디. 목록에 없는 종류는 하나당 1점이고 언급하지 않는다.")]
        [SerializeField] private LeftoverRule[] _leftoverRules = new LeftoverRule[0];

        [Tooltip("별점별 첫마디. 0번째가 별 1개다.")]
        [SerializeField] private StarLines[] _openingLines = new StarLines[StarCount];

        [Tooltip("남은 것에 대한 한마디를 최대 몇 개까지 잇는지. 많이 남은 것부터 고른다.")]
        [Min(0)] [SerializeField] private int _maxLeftoverMentions = 2;

        [Header("별점 기준")]
        [Tooltip("남은 점수가 이 이하면 별 4개다. 먼지 한두 톨 수준. 0이면 별 5개다.")]
        [Min(1)] [SerializeField] private int _fourStarMaxScore = 3;
        [Tooltip("처음 점수 대비 남은 점수가 이 비율 이상이면 별 1개다. 절반도 치우지 못한 수준.")]
        [Range(0f, 1f)] [SerializeField] private float _oneStarRemainingRatio = 0.5f;
        [Tooltip("처음 점수 대비 남은 점수가 이 비율 이상이면 별 2개, 미만이면 별 3개다.")]
        [Range(0f, 1f)] [SerializeField] private float _twoStarRemainingRatio = 0.25f;

        private const int StarCount = 5;

        public int ReviewerCount => _reviewers.Length;

        public Reviewer GetReviewer(int index) => _reviewers[index];

        /// <summary>남은 지저분함들을 하나의 점수로 바꾼다.</summary>
        public int Score(Dictionary<string, int> leftovers)
        {
            int score = 0;
            foreach (KeyValuePair<string, int> leftover in leftovers)
                score += leftover.Value * WeightOf(leftover.Key);
            return score;
        }

        /// <summary>
        /// 남은 점수로 별점을 매긴다. 별 5개와 4개는 남은 양 그대로, 1~3개는 처음보다
        /// 얼마나 남았는지의 비율로 본다. 부딪쳐 흩어진 털이 더해져 100%를 넘을 수도 있다.
        /// </summary>
        public int RateStars(int remainingScore, int initialScore)
        {
            if (remainingScore <= 0)
                return 5;
            if (remainingScore <= _fourStarMaxScore)
                return 4;
            float remainingRatio = (float)remainingScore / Mathf.Max(1, initialScore);
            if (remainingRatio >= _oneStarRemainingRatio)
                return 1;
            return remainingRatio >= _twoStarRemainingRatio ? 2 : 3;
        }

        /// <summary>별점의 첫마디에, 점수로 가장 눈에 띄는 것부터 한마디씩 잇는다.</summary>
        public string WriteComment(int stars, Dictionary<string, int> leftovers)
        {
            var sentences = new List<string>();
            if (stars - 1 < _openingLines.Length)
                AddRandomLine(sentences, _openingLines[stars - 1].Lines);

            var mentions = new List<LeftoverRule>();
            foreach (LeftoverRule rule in _leftoverRules)
            {
                if (leftovers.TryGetValue(rule.Kind, out int count) && count >= rule.MinCount)
                    mentions.Add(rule);
            }
            mentions.Sort((left, right) =>
                (leftovers[right.Kind] * right.Weight).CompareTo(leftovers[left.Kind] * left.Weight));
            for (int index = 0; index < mentions.Count && index < _maxLeftoverMentions; index++)
                AddRandomLine(sentences, mentions[index].Lines);

            return string.Join(" ", sentences);
        }

        private int WeightOf(string kind)
        {
            foreach (LeftoverRule rule in _leftoverRules)
            {
                if (rule.Kind == kind)
                    return rule.Weight;
            }

            return 1;
        }

        private static void AddRandomLine(List<string> sentences, string[] lines)
        {
            if (lines != null && lines.Length > 0)
                sentences.Add(lines[UnityEngine.Random.Range(0, lines.Length)]);
        }
    }
}
