import {test} from "node:test";
import {AppRouterContext,type AppRouterInstance} from "next/dist/shared/lib/app-router-context.shared-runtime.js";
const testRouter={bfcacheId:"test",back(){},forward(){},push(){},replace(){},refresh(){},prefetch(){}} satisfies AppRouterInstance;
import assert from "node:assert/strict";
import {createElement} from "react";
import {renderToStaticMarkup} from "react-dom/server";
import {MeasuredWorkflowFeatures} from "../src/modules/component-04/components/MeasuredWorkflowFeatures";
import {OfficerAssessmentResult} from "../src/modules/component-04/components/OfficerAssessmentResult";
import type {RequestReport} from "../src/modules/component-04/services/officerFlows";
import {assessWorkflowDuration} from "../src/modules/component-04/services/workflowDuration";
import {KiwulaAssessmentWorkspace} from "../src/modules/component-04/components/KiwulaAssessmentWorkspace";
import {c4Navigation} from "../src/modules/component-04/services/c4Navigation";
test("C4 proposal and regulatory navigation have distinct preserved deep links",()=>{
 assert.equal(c4Navigation.find(x=>x.label==="Proposals")?.href,"/component-04/assessments");
 assert.equal(c4Navigation.find(x=>x.label==="Regulatory Screening")?.href,"/component-04/assessments/regulatory");
 assert.equal(new Set(c4Navigation.map(x=>x.href)).size,c4Navigation.length);
});
test("Proposals initially render only the listing and separate view/screen actions",()=>{
 const html=renderToStaticMarkup(createElement(AppRouterContext.Provider,{value:testRouter},createElement(KiwulaAssessmentWorkspace)));
 assert.match(html,/View Proposal Data/);assert.match(html,/Start Screening/);assert.match(html,/aria-expanded="false"/);
 assert.doesNotMatch(html,/id="proposal-details"|<h2>Proposal information/);
});
test("Regulatory direct route is held until persisted Early prerequisite is selected",()=>{
 const html=renderToStaticMarkup(createElement(AppRouterContext.Provider,{value:testRouter},createElement(KiwulaAssessmentWorkspace,{engine:"regulatory"})));
 assert.match(html,/Complete or explicitly select a finalized saved Early screening/);assert.doesNotMatch(html,/Run Regulatory Screening|View Proposal Data/);
});
test("All nine measured feature values preserve precision and show units separately from model identity",()=>{
 const result={eventCount:7,elapsedDays:17.123456789,maxGapHours:43.25,meanGapHours:13.75,uniqueActivities:6,repeatedActivityCount:1,resourceHandoffs:5,institutionSwitches:4,distinctResources:3,modelVersion:"v1",anomalyScore:.6704623651406526,threshold:.5743688923115832,inputSha256:"input-digest",modelArtifactSha256:"artifact-digest"};
 const html=renderToStaticMarkup(createElement(MeasuredWorkflowFeatures,{result}));
 assert.match(html,/17.123456789/);assert.match(html,/43.25/);assert.match(html,/days/);assert.match(html,/hours/);assert.match(html,/<details[^>]*><summary>Technical details<\/summary>/);assert.doesNotMatch(html.split("<details")[0],/0\.6704623651406526|artifact-digest/);assert.match(html,/0.6704623651406526/);assert.match(html,/artifact-digest/);assert.match(html,/Distinct resources/);
 assert.match(html,/first recorded step to the last recorded step/);assert.match(html,/responsibility moved to a different recorded person or resource/);assert.match(html,/nine measurements below are considered together/i);
 assert.doesNotMatch(html,/Send results to Workflow Governance/);
});
test("Saved workflow result keeps only the disabled governance handoff in its action row",()=>{
 const report={id:"saved-workflow",kind:"anomaly",state:"Saved",sourceVersion:"1",createdAtUtc:"2026-10-25T00:00:00Z",investigationId:null,earlyAssessmentId:null,anomalyAssessmentId:"assessment",audit:[],result:{eventCount:7,elapsedDays:17,maxGapHours:72,meanGapHours:68,uniqueActivities:7,repeatedActivityCount:0,resourceHandoffs:6,institutionSwitches:6,distinctResources:5,anomalyScore:.67,threshold:.57,flagged:true,modelVersion:"v1",modelArtifactSha256:"artifact",inputSha256:"input",advisoryNote:"Advisory."}} satisfies RequestReport;
 const html=renderToStaticMarkup(createElement(OfficerAssessmentResult,{report}));
 assert.match(html,/<div class="toolbar"><button[^>]*disabled=""[^>]*>Send results to Workflow Governance<\/button><\/div>/);
 assert.doesNotMatch(html,/Open Saved Report/);
 assert.match(html,/model&#x27;s reference workflows/);
});
test("Workflow duration display recommends review only outside the 14 to 60 day boundaries",()=>{
 const timeline=(first:string,last:string)=>({eventTimeZone:"Asia/Colombo",events:[{timestamp:first},{timestamp:last}]});
 const t=timeline("2026-02-01T09:00:00+05:30","2026-03-01T09:00:00+05:30");
 assert.deepEqual(assessWorkflowDuration(t,13.99),{status:"warning-short",message:"Review recommended: the recorded workflow took less than 14 days. This is an advisory signal, not a finding of misconduct."});
 assert.equal(assessWorkflowDuration(t,14)?.status,"acceptable");
 assert.deepEqual(assessWorkflowDuration(t,30),{status:"acceptable",message:"The recorded workflow duration is within the expected 14 to 60 day range."});
 assert.equal(assessWorkflowDuration(t,60)?.status,"acceptable");
 assert.deepEqual(assessWorkflowDuration(t,60.5),{status:"warning-long",message:"Review recommended: the recorded workflow took more than 60 days. This is an advisory signal, not a finding of misconduct."});
 assert.equal(assessWorkflowDuration(undefined,30),null);
 assert.equal(assessWorkflowDuration(timeline("2026-02-01T09:00:00+05:30","2026-02-02T09:00:00+05:30"),-1),null);
 const html=renderToStaticMarkup(createElement(MeasuredWorkflowFeatures,{result:{eventCount:2,elapsedDays:74,maxGapHours:1776,meanGapHours:1776,uniqueActivities:2,repeatedActivityCount:0,resourceHandoffs:1,institutionSwitches:1,distinctResources:2,modelVersion:"v1",anomalyScore:.67,threshold:.57,inputSha256:"input"},timeline:timeline("2026-01-31T09:00:00+05:30","2026-04-15T09:00:00+05:30")}));
 assert.match(html,/Review recommended: the recorded workflow took more than 60 days\./);
 assert.match(html,/<section class="durationCard"[^>]*><h4>Workflow duration<\/h4>/);
 assert.match(html,/Timing guide: a recorded workflow is within the expected range when it takes from 14 to 60 days\./);
});

test("The headline shows the duration rule even when the model did not flag the sequence",async()=>{
 const {anomalyHeadline}=await import("../src/modules/component-04/services/workflowDuration");
 for(const days of [13,61])assert.match(anomalyHeadline(false,days,"FLAGGED"),/Review recommended: case duration/);
 for(const days of [14,60])assert.equal(anomalyHeadline(false,days,"FLAGGED"),"No unusual workflow activity flagged");
 assert.equal(anomalyHeadline(true,90,"FLAGGED"),"FLAGGED");
});
