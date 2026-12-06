<!-- version: 1.0.0 -->
Finish the investigation by calling `conclude_investigation` exactly once.

- `outcome`: `concluded` if at least one hypothesis is supported by evidence, otherwise `inconclusive`.
- `summary`: a short executive summary for engineers. Every factual statement needs evidence ids in `summary_evidence_ids`. Say clearly what is unknown, including business impact if it was not measured.
- `recommendations`: concrete next steps. Mark each as `verification` (confirm or rule out a cause) or `remediation` (reduce impact or fix), and cite evidence ids. You do not perform them; humans do.
- Never present an unsupported hypothesis as a confirmed root cause.
