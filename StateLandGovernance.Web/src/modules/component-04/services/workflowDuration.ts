export type WorkflowTimeline={eventTimeZone?:string;events:ReadonlyArray<{timestamp:string}>};
export type WorkflowDurationAssessment={status:"warning-short"|"warning-long"|"acceptable";message:string};

/**
 * Whole-case duration rule confirmed by the study owner's officers and supervisor (same limits as the backend rule
 * `workflow_duration_rule_v1`): a completed case that takes more than 60 days or fewer than 14 days from its first to
 * its last event is unusual and recommended for review. Both limits are strict: exactly 14 or exactly 60 days is in range.
 * Advisory only: not a finding of misconduct and not a proven statutory deadline.
 */
export const MINIMUM_CASE_DAYS=14;
export const MAXIMUM_CASE_DAYS=60;

export function isOutsideCaseDurationRange(elapsedDays:number):boolean{
 return Number.isFinite(elapsedDays)&&elapsedDays>=0&&(elapsedDays<MINIMUM_CASE_DAYS||elapsedDays>MAXIMUM_CASE_DAYS);
}

/** Headline for a saved result: the duration rule must be visible even when the model did not flag the sequence. */
export function anomalyHeadline(flagged:boolean|undefined,elapsedDays:number,whenFlagged:string):string{
 if(flagged===true)return whenFlagged;
 if(isOutsideCaseDurationRange(elapsedDays))return `Review recommended: case duration is outside ${MINIMUM_CASE_DAYS} to ${MAXIMUM_CASE_DAYS} days`;
 return flagged===false?"No unusual workflow activity flagged":"Flag status unavailable";
}

export function assessWorkflowDuration(timeline:WorkflowTimeline|undefined,elapsedDays:number):WorkflowDurationAssessment|null{
 if(!Number.isFinite(elapsedDays)||elapsedDays<0||!timeline||timeline.events.length<2)return null;
 if(elapsedDays<MINIMUM_CASE_DAYS)return {status:"warning-short",message:`Review recommended: the recorded workflow took less than ${MINIMUM_CASE_DAYS} days. This is an advisory signal, not a finding of misconduct.`};
 if(elapsedDays>MAXIMUM_CASE_DAYS)return {status:"warning-long",message:`Review recommended: the recorded workflow took more than ${MAXIMUM_CASE_DAYS} days. This is an advisory signal, not a finding of misconduct.`};
 return {status:"acceptable",message:`The recorded workflow duration is within the expected ${MINIMUM_CASE_DAYS} to ${MAXIMUM_CASE_DAYS} day range.`};
}
