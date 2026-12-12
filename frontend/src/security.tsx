import React,{useEffect,useState,useCallback} from 'react';
import {Activity,ShieldCheck,KeyRound,RefreshCw,ChevronLeft,ChevronRight} from 'lucide-react';
import {api,date,message,User} from './api';

type Audit={id:number;actorId:string;actorEmail:string|null;operation:string;target:string;statusCode:number;traceId:string;createdUtc:string};
type Status={runtime:{uptimeSeconds:number;requests:number;serverErrors:number;averageMs:number};emailEnabled:boolean;emailStates:{state:string;count:number}[];aiEnabled:boolean};
export function AccountPage({user,logout}:{user:User;logout:()=>void}){
 const [current,setCurrent]=useState(''),[next,setNext]=useState(''),[confirm,setConfirm]=useState(''),[error,setError]=useState(''),[busy,setBusy]=useState(false);
 return <section className="panel extra-panel"><div className="security-heading"><KeyRound size={23}/><div><h3>Password & sign-in</h3><p className="muted">{user.email} · {user.roles.join(' / ')}</p></div></div><p className="muted">Changing your password signs you out and invalidates existing sessions.</p><form className="form account-form" onSubmit={async e=>{e.preventDefault();setError('');if(next!==confirm){setError('New passwords do not match.');return}setBusy(true);try{await api('/account/password','POST',{currentPassword:current,newPassword:next});logout()}catch(e){setError(message(e))}finally{setBusy(false)}}}><label>Current password<input type="password" autoComplete="current-password" value={current} onChange={e=>setCurrent(e.target.value)} required maxLength={128}/></label><label>New password<input type="password" autoComplete="new-password" value={next} onChange={e=>setNext(e.target.value)} required minLength={12} maxLength={128}/></label><label>Confirm new password<input type="password" autoComplete="new-password" value={confirm} onChange={e=>setConfirm(e.target.value)} required minLength={12} maxLength={128}/></label><p className="muted">At least 12 characters with uppercase, lowercase, a digit and a symbol.</p>{error&&<p className="error" role="alert">{error}</p>}<button className="primary" disabled={busy}>{busy?'Updating…':'Change password'}</button></form></section>
}
const auditLabel=(operation:string):string=>{
 const names:Record<string,string>={
  'POST /api/auth/login':'Sign in',
  'POST /api/auth/logout':'Sign out',
  'POST /api/account/password':'Password change',
  'POST /api/admin/users':'Create user',
  'PATCH /api/admin/users/{id}/role':'Change user role',
  'PUT /api/admin/users/{id}/membership':'Update membership',
  'POST /api/admin/departments':'Create department',
  'POST /api/admin/teams':'Create support team',
  'PUT /api/admin/assignment-rules/{category}':'Update assignment rule'
 };
 return names[operation]??operation;
};
function AuditOutcome({status}:{status:number}){
 const kind=status>=500?'error':status>=400?'rejected':status>=200&&status<300?'success':'neutral';
 const label=kind==='success'?'Success':kind==='rejected'?'Rejected':kind==='error'?'Server error':'Other';
 return <span className={'audit-outcome '+kind}>{status} · {label}</span>
}
export function SecurityPage(){
 const [status,setStatus]=useState<Status|null>(null),[audit,setAudit]=useState<Audit[]>([]),[index,setIndex]=useState(1),[total,setTotal]=useState(0),[error,setError]=useState(''),[ready,setReady]=useState('Checking…'),[refresh,setRefresh]=useState(0);
 useEffect(()=>{let active=true;Promise.all([api<Status>('/admin/security/status'),api<{items:Audit[];total:number}>('/admin/security/audit?page='+index)]).then(([s,a])=>{if(active){setStatus(s);setAudit(a.items);setTotal(a.total);setError('')}}).catch(e=>{if(active)setError(message(e))});api<{status:string}>('/ready').then(r=>{if(active)setReady(r.status==='ready'?'Ready':'Unavailable')}).catch(()=>{if(active)setReady('Unavailable')});return()=>{active=false}},[index,refresh]);
 const r=status?.runtime;
 const metrics=[['Uptime',r?Math.floor(r.uptimeSeconds/60)+' min':'—'],['API requests',r?.requests??'—'],['Server errors',r?.serverErrors??'—'],['Avg. response',r?r.averageMs+' ms':'—']];
 return <>{error&&<p className="error" role="alert">{error}</p>}<div className="security-metrics">{metrics.map(([k,v])=><div className="security-metric" key={k}><span className="muted">{k}</span><strong>{v}</strong></div>)}</div><section className="panel extra-panel"><div className="security-heading"><Activity size={21}/><div><h3>Service health</h3><p className="muted">Current server process and configured integrations</p></div><button className="secondary" onClick={()=>setRefresh(v=>v+1)}><RefreshCw size={15}/> Refresh</button></div><div className="security-status"><div><span>Database readiness</span><strong>{ready}</strong></div><div><span>OpenRouter</span><strong>{status?.aiEnabled?'Configured':'Not configured'}</strong></div><div><span>SMTP email</span><strong>{status?.emailEnabled?'Enabled':'Disabled'}</strong></div>{status?.emailStates.map(s=><div key={s.state}><span>Email · {s.state}</span><strong>{s.count}</strong></div>)}</div><p className="muted">Runtime metrics reset on restart. Configured integrations are not proof of connectivity.</p></section><section className="panel"><div className="panel-title"><div><h3>Administrative audit</h3><p className="muted">{total} recorded operations · Admin only</p></div><ShieldCheck size={20}/></div><div className="table-scroll"><table className="audit-table"><thead><tr><th>Time</th><th>Operation</th><th>Actor</th><th>Result</th><th>Details</th></tr></thead><tbody>{audit.map(a=><tr key={a.id}><td>{date(a.createdUtc)}</td><td><strong>{auditLabel(a.operation)}</strong></td><td>{a.actorId==='anonymous'?'Anonymous':a.actorEmail||'Unknown user'}</td><td><AuditOutcome status={a.statusCode}/></td><td><details className="audit-details"><summary>Technical details</summary><dl><dt>API operation</dt><dd>{a.operation}</dd><dt>Actor ID</dt><dd>{a.actorId}</dd>{a.target&&<><dt>Target ID</dt><dd>{a.target}</dd></>}<dt>Trace ID</dt><dd>{a.traceId}</dd></dl></details></td></tr>)}</tbody></table>{!audit.length&&<div className="empty">No administrative activity recorded.</div>}</div><div className="pagination"><span className="muted">Page {index} of {Math.max(1,Math.ceil(total/50))}</span><div><button className="icon-btn" disabled={index<=1} onClick={()=>setIndex(v=>v-1)} aria-label="Previous audit page"><ChevronLeft/></button><button className="icon-btn" disabled={index*50>=total} onClick={()=>setIndex(v=>v+1)} aria-label="Next audit page"><ChevronRight/></button></div></div></section></>
}
