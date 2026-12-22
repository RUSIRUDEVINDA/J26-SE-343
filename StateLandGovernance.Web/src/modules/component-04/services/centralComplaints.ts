import {developmentApiBase,readDevelopmentSession} from "@/lib/developmentSession";
import type {HandlingState,HandlingView} from "./complaintHandling";
import type {Complaint, ComplaintDetail} from "./registeredComplaints";
export type Assignment = {id:string;complaintId:string;revision:number;targetActorId:string;targetOfficeCode:string;assignedAtUtc:string;reason:string};
export type Officer = {actorId:string;displayName:string;officeCode:string};
export type CentralItem = {complaint:Pick<Complaint,"id"|"subject"|"submittedAtUtc"|"classificationState"|"reviewStatus">;assignment:Assignment|null;targetEligible:boolean;handling:HandlingState};
export type CentralDetail = {detail:ComplaintDetail;assignment:Assignment|null;targetEligible:boolean;handling:HandlingView};
export type AssignmentInput = {expectedHandlingRevision:number;submissionKey:string;expectedAssignmentRevision:number;targetActorId:string;reason:string};
const base="/api/governance-intelligence/central-complaints";

async function centralMessage(response:Response){
 let reported="";
 try{const problem=await response.json() as {detail?:string;title?:string}|null;reported=problem?.detail??problem?.title??"";}catch{reported="";}
 if(reported)return reported;
 return response.status===401?"Session expired. Sign in again."
  :response.status===403?"Central access has not been granted to this session."
  :response.status===409?"The current assignment changed. Refresh the complaint before a new routing choice."
  :"Central complaint request unavailable. Refresh before trying again.";
}

/**
 * Central reads and assignment transport, on the portal session the rest of Component 4 uses.
 * The session is read on every call, so a changed or revoked session is never reused. Reads are
 * no-store GETs; none of these routes requests classification or any machine prediction.
 * The backend remains authoritative: this only carries the bearer it was given.
 */
async function central<T>(path:string,body?:unknown):Promise<T>{
 const session=readDevelopmentSession();
 const headers:Record<string,string>={};
 if(session)headers.Authorization=`Bearer ${session.accessToken}`;
 if(body!==undefined)headers["Content-Type"]="application/json";
 const response=await fetch(`${developmentApiBase()}${base}${path}`,{
  method:body===undefined?"GET":"POST",
  cache:"no-store",
  headers,
  body:body===undefined?undefined:JSON.stringify(body)});
 if(!response.ok)throw new Error(await centralMessage(response));
 return response.json() as Promise<T>;
}

export const centralComplaintsApi={
 capabilities:()=>central<{canRead:boolean;canAssign:boolean}>("/capabilities"),
 queue:(handling:"unassigned"|"commissioner"|"ds"|"terminal",cursor?:string)=>central<{items:CentralItem[];nextCursor:string|null}>(`?handling=${handling}${cursor?`&cursor=${encodeURIComponent(cursor)}`:""}`),
 list:(assignment:"assigned"|"unassigned",cursor?:string)=>central<{items:CentralItem[];nextCursor:string|null}>(`?assignment=${assignment}${cursor?`&cursor=${encodeURIComponent(cursor)}`:""}`),
 detail:(id:string)=>central<CentralDetail>(`/${encodeURIComponent(id)}`),
 officers:()=>central<Officer[]>("/officers"),
 history:(id:string)=>central<Assignment[]>(`/${encodeURIComponent(id)}/assignments`),
 assign:(id:string,input:AssignmentInput)=>central<{event:Assignment;current:Assignment;reused:boolean}>(`/${encodeURIComponent(id)}/assignments`,input)
};
