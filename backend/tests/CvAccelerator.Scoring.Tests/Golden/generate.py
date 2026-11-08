"""Writes expected.json from cases.json with the real Resume Matcher code (no LLM, no database).

docker run --rm --entrypoint python --workdir /app/backend \
  -v "$PWD/backend/tests/CvAccelerator.Scoring.Tests/Golden:/golden" \
  ghcr.io/srbhr/resume-matcher:1.4.0 /golden/generate.py
"""

import json

from app.services.ats import compute_ats_score
from app.services.refiner import analyze_keyword_gaps, calculate_keyword_match

with open("/golden/cases.json", encoding="utf-8") as f:
    cases = json.load(f)

expected = {}
for case in cases:
    resume, keywords, master = case["resume"], case["keywords"], case["master"]
    gaps = analyze_keyword_gaps(keywords, resume, master)
    score = compute_ats_score(
        refined_resume=resume,
        job_keywords=keywords,
        keyword_match_percentage=calculate_keyword_match(resume, keywords),
        missing_keywords=gaps.non_injectable_keywords,
        injectable_keywords=gaps.injectable_keywords,
    )
    del score["recommendations"]
    expected[case["name"]] = score

with open("/golden/expected.json", "w", encoding="utf-8") as f:
    json.dump(expected, f, ensure_ascii=False, indent=2, sort_keys=True)
    f.write("\n")
