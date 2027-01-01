"use client";

import { useEffect, useState } from "react";
import { Button } from "@/shared/components/Button";
import {
  dismissSuggestion, institutionLabel, readDismissed, visibleSuggestions, writeDismissed,
  type DismissedSuggestion, type PlanSuggestion,
} from "../services/suggestedInstitutions";

type Props = {
  caseId: string;
  suggestions: PlanSuggestion[];
  /** True while the DS can add: before plan approval from the plan page, or from the execution workspace within its limits. Otherwise the list is for information. */
  canAdd: boolean;
  busy?: boolean;
  onAdd?: (suggestion: PlanSuggestion) => void | Promise<void>;
};

export function SuggestedInstitutions({ caseId, suggestions, canAdd, busy = false, onAdd }: Props) {
  const [dismissed, setDismissed] = useState<DismissedSuggestion[]>([]);
  useEffect(() => { setDismissed(readDismissed(typeof window === "undefined" ? undefined : window.localStorage, caseId)); }, [caseId]);
  const visible = visibleSuggestions(suggestions, dismissed);
  if (visible.length === 0) return null;
  function dismiss(institution: string) {
    const next = dismissSuggestion(dismissed, institution, new Date());
    setDismissed(next);
    writeDismissed(window.localStorage, caseId, next);
  }
  return <section aria-label="Suggested institutions">
    <h3>Suggested institutions</h3>
    <p>These are not part of the plan. They are offered because of the proposed land use, extent or district.
      {canAdd ? " The DS decides whether to add each one." : " They can be added when the DS is able to change the plan; the note above says when that is."}</p>
    <ul>
      {visible.map(suggestion => <li key={suggestion.institution}>
        <strong>{institutionLabel(suggestion.institution)}</strong>
        <p>{suggestion.reason}</p>
        <small>Rule {suggestion.ruleIds.join(", ")}</small>
        <div>
          {canAdd && onAdd && <Button disabled={busy} onClick={() => void onAdd(suggestion)}>Add to workflow</Button>}
          <Button disabled={busy} onClick={() => dismiss(suggestion.institution)}>Dismiss</Button>
        </div>
      </li>)}
    </ul>
    <p><small>Dismissing hides a suggestion in this browser only. It is not recorded on the server.</small></p>
  </section>;
}
