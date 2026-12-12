let csrf='';
export class ApiError extends Error{constructor(public status:number,message:string){super(message)}}
export async function api<T=void>(path:string,method='GET',body?:unknown,signal?:AbortSignal):Promise<T>{
 const headers:Record<string,string>={};
 if(method!=='GET'){headers['X-CSRF-TOKEN']=csrf;headers['Content-Type']='application/json'}
 const response=await fetch('/api'+path,{method,headers,credentials:'same-origin',signal,body:method==='GET'?undefined:JSON.stringify(body??{})});
 const data=await response.json().catch(()=>null);
 if(!response.ok)throw new ApiError(response.status,data?.error||('Request failed ('+response.status+')'));
 return data as T;
}
export async function refreshToken(){csrf=(await api<{token:string}>('/auth/csrf')).token}
export type User={id:string;email:string;roles:string[];departmentId?:number|null;teamId?:number|null};
export type Person={id:string;email:string};
export type Ticket={id:number;title:string;category:string;priority:string;status:string;requester:string;assignee:string|null;assigneeId:string|null;createdUtc:string;updatedUtc:string;dueUtc:string;overdue:boolean;version:string};
export type Detail={ticket:Ticket;description:string;comments:{id:number;body:string;author:string;createdUtc:string}[];events:{id:number;action:string;actor:string;createdUtc:string}[]};
export type Metrics={total:number;open:number;inProgress:number;resolved:number;overdue:number};
export type Organization={departments:{id:number;name:string}[];teams:{id:number;name:string;departmentId:number}[];memberships:{userId:string;departmentId:number|null;teamId:number|null}[]};
export type Asset={id:number;tag:string;name:string;type:string;status:string;ownerId:string|null;departmentId:number|null;notes:string;version:string};
export const statuses=['Open','InProgress','Resolved','Closed'], priorities=['Low','Medium','High','Critical'], categories=['Hardware','Software','Network','Access','Other'];
export const assetTypes=['Laptop','Desktop','Monitor','Network','Phone','License','Other'], assetStatuses=['Available','Assigned','Maintenance','Retired'];
export const label=(s:string)=>s==='InProgress'?'In progress':s;
export function date(s:string){const d=new Date(/[zZ]$|[+-]\d\d:\d\d$/.test(s)?s:s+'Z');return d.toLocaleString(undefined,{month:'short',day:'numeric',hour:'2-digit',minute:'2-digit'})}
export const message=(e:unknown)=>e instanceof Error?e.message:String(e);
