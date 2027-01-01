import type {HandlingView} from "./complaintHandling";
import {developmentApiBase,readDevelopmentSession} from "@/lib/developmentSession";
export type Attempt={id:string;startedAtUtc:string;finishedAtUtc:string|null;state:string;assessmentId:string|null;failureCode:string|null};
export type Complaint={id:string;applicantId:string;subject:string;complaintText:string;caseId:string|null;parcelId:string|null;submittedAtUtc:string;revision:number;classificationState:string;reviewStatus:string;attempts:Attempt[];landAddress?:string|null;unverifiedCaseReference?:string|null;unverifiedParcelReference?:string|null;reviews:{id:string;actorId:string;atUtc:string;status:string;reason:string}[]};
export type Classification={assessmentId:string;predictedCategory:string;modelVersion:string;classProbabilities:Record<string,number>;advisoryNote:string;closedSetNote:string;assessedAtUtc:string};
export type ComplaintDetail={complaint:Complaint;classifications:Classification[];handling?:HandlingView};
export type ComplaintSubmission={submissionKey:string;subject:string;complaintText:string;caseReference:string|null;parcelId:string|null;landAddress?:string|null};
const base="/api/governance-intelligence/registered-complaints";
function session(){const current=readDevelopmentSession();if(!current)throw new Error("Sign in to manage complaints.");return current;}

async function complaintMessage(response:Response){
 let reported="";
 try{const problem=await response.json() as {detail?:string;title?:string}|null;reported=problem?.detail??problem?.title??"";}catch{reported="";}
 if(reported)return reported;
 return response.status===401?"Session expired. Sign in again."
  :response.status===403?"This account cannot access this complaint."
  :response.status===409?"The complaint changed since it was read. Refresh before trying again."
  :"Complaint request unavailable. Refresh before trying again.";
}

/**
 * Carries the portal session the rest of Component 4 uses. The session is read on every call, so a
 * changed or revoked session is never reused. The backend remains authoritative for every permission.
 */
async function complaintApi<T>(path:string,body?:unknown):Promise<T>{
 const current=session();
 const headers:Record<string,string>={Authorization:`Bearer ${current.accessToken}`};
 if(body!==undefined)headers["Content-Type"]="application/json";
 const response=await fetch(`${developmentApiBase()}${base}${path}`,{
  method:body===undefined?"GET":"POST",
  cache:"no-store",
  headers,
  body:body===undefined?undefined:JSON.stringify(body)});
 if(!response.ok)throw new Error(await complaintMessage(response));
 return response.json() as Promise<T>;
}
export function classificationMessage(c:Complaint){return c.classificationState==="Classified"?"Model classification saved. Allegations remain unverified.":c.classificationState==="InProgress"?"Classification in progress. If interrupted, retry after five minutes.":c.classificationState==="Failed"?"Complaint saved; classification failed. A controlled retry is available.":"Complaint saved; classification pending.";}
export function canRetry(c:Complaint,now=Date.now()){const last=c.attempts.at(-1);return c.classificationState!=="Classified"&&(c.classificationState!=="InProgress"||(!!last&&new Date(last.startedAtUtc).getTime()+300000<=now));}
export function submissionKey(){const key="registered-complaint-submission-key";let value=sessionStorage.getItem(key);if(!value){value=crypto.randomUUID();sessionStorage.setItem(key,value);}return value;}
export function clearSubmissionKey(){sessionStorage.removeItem("registered-complaint-submission-key");}
export const complaintsApi={
 intakeCapabilities:()=>complaintApi<{version:string;unverifiedLandLocation:boolean}>("/intake-capabilities"),
 list:()=>complaintApi<Complaint[]>(""),
 detail:(id:string)=>complaintApi<ComplaintDetail>(`/${encodeURIComponent(id)}`),
 submit:(data:ComplaintSubmission)=>complaintApi<Complaint>("",data),
 retry:(c:Complaint)=>complaintApi<Complaint>(`/${encodeURIComponent(c.id)}/classification-retries`,{revision:c.revision}),
 review:(c:Complaint,status:string,reason:string,expectedHandlingRevision:number=0)=>complaintApi<Complaint>(`/${encodeURIComponent(c.id)}/reviews`,{revision:c.revision,status,reason,expectedHandlingRevision})
};
