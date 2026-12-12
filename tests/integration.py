"""Black-box integration checks. Run only against a fresh local demo database."""
import http.cookiejar
import json
import time
import unittest
import urllib.error
import urllib.request
BASE = "http://localhost:5080"

class Client:
    def __init__(self):
        self.opener=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.token=None
    def request(self,path,method="GET",body=None,expected=200,csrf=True):
        headers={"Accept":"application/json"}
        if method!="GET":
            headers["Content-Type"]="application/json"
            if csrf and self.token: headers["X-CSRF-TOKEN"]=self.token
        req=urllib.request.Request(BASE+path,data=None if body is None else json.dumps(body).encode(),headers=headers,method=method)
        try:
            resp=self.opener.open(req,timeout=10)
        except urllib.error.HTTPError as error:
            resp=error
        with resp:
            raw=resp.read()
            if resp.status!=expected: raise AssertionError(f"{method} {path}: expected {expected}, got {resp.status}: {raw[:500]}")
            try: return json.loads(raw)
            except (ValueError,TypeError): return raw
    def csrf(self): self.token=self.request("/api/auth/csrf")["token"]
    def login(self,email,password="DemoOnly!2026"):
        self.csrf()
        self.request("/api/auth/login","POST",{"email":email,"password":password})
        self.csrf()
        return self.request("/api/auth/me")

class Integration(unittest.TestCase):
    def test_end_to_end(self):
        anonymous=Client()
        self.assertIn(b"Relay",anonymous.request("/"))
        anonymous.request("/api/tickets",expected=401)
        anonymous.request("/api/auth/login","POST",{"email":"admin@desk.local","password":"DemoOnly!2026"},expected=400,csrf=False)
        admin=Client(); admin.login("admin@desk.local")
        agent=Client(); agent_user=agent.login("agent@desk.local")
        requester=Client(); requester.login("requester@desk.local")
        requester.request("/api/assets",expected=403)
        agent.request("/api/admin/users",expected=403)
        requester.request("/api/organization",expected=403)
        created=admin.request("/api/admin/users","POST",{"email":"second@desk.local","password":"TestOnly!2026Strong","role":"Requester"},expected=201)
        second=Client();second.login("second@desk.local","TestOnly!2026Strong")
        ticket=requester.request("/api/tickets","POST",{"title":"Integration test ticket","description":"An end to end verification request","category":"Network","priority":"High"},expected=201)["id"]
        second.request(f"/api/tickets/{ticket}",expected=404)
        second.request(f"/api/tickets/{ticket}/comments","POST",{"body":"Not allowed"},expected=404)
        d=agent.request(f"/api/tickets/{ticket}")["ticket"]
        payload={"status":"InProgress","priority":"High","assigneeId":agent_user["id"],"version":d["version"]}
        requester.request(f"/api/tickets/{ticket}","PATCH",payload,expected=403)
        agent.request(f"/api/tickets/{ticket}","PATCH",{**payload,"status":"Closed"},expected=400)
        agent.request(f"/api/tickets/{ticket}","PATCH",payload)
        agent.request(f"/api/tickets/{ticket}","PATCH",payload,expected=409)
        requester.request(f"/api/tickets/{ticket}/comments","POST",{"body":"Additional context"})
        self.assertEqual(agent.request(f"/api/tickets/{ticket}")["comments"][0]["body"],"Additional context")
        self.assertGreaterEqual(agent.request("/api/dashboard")["total"],1)
        self.assertTrue(agent.request("/api/dashboard/priorities"))
        self.assertIn("items",agent.request("/api/tickets?overdue=true"))
        dep=admin.request("/api/admin/departments","POST",{"name":"Integration department"},expected=201)["id"]
        team=admin.request("/api/admin/teams","POST",{"name":"Integration team","departmentId":dep},expected=201)["id"]
        admin.request("/api/admin/users/"+agent_user["id"]+"/membership","PUT",{"departmentId":dep,"teamId":team})
        agent.request(f"/api/tickets/{ticket}/team","PUT",{"teamId":team})
        self.assertEqual(agent.request(f"/api/tickets/{ticket}/team")["teamId"],team)
        asset=agent.request("/api/assets","POST",{"tag":"TEST-001","name":"Test laptop","type":"Laptop","status":"Assigned","ownerId":created["id"],"departmentId":dep,"notes":"Integration"})
        agent.request("/api/assets/"+str(asset["id"]),"PUT",{"tag":"TEST-001","name":"Test laptop","type":"Laptop","status":"Available","ownerId":None,"departmentId":dep,"notes":"","version":asset["version"]})
        admin.request("/api/admin/users/"+created["id"]+"/role","PATCH",{"role":"Agent"})
        second.request("/api/auth/me",expected=401)
        second.login("second@desk.local","TestOnly!2026Strong")
        second.request("/api/assets")
        # The former knowledge module is no longer exposed.
        requester.request("/api/knowledge",expected=404)
        agent.request("/api/knowledge","POST",{"title":"Removed"},expected=404)
        # Rules remain independent of stored articles; cloud AI is optional.
        hint=requester.request("/api/assistant","POST",{"title":"VPN connection fails","description":"The VPN network is unavailable","useAi":False})
        self.assertEqual(hint["category"],"Network")
        self.assertEqual(hint["source"],"Rules")
        offline_cloud=requester.request("/api/assistant","POST",{"title":"DNS fails","description":"DNS resolution is unavailable","useCloud":True},expected=503)
        self.assertIn("not configured",offline_cloud["error"])
        self.assertNotIn("suggestion",offline_cloud)
        requester.request("/api/reports/summary",expected=403)
        self.assertTrue(agent.request("/api/reports/tickets/xlsx").startswith(b"PK"))
        self.assertTrue(agent.request("/api/reports/tickets/pdf").startswith(b"%PDF-"))
        agent.request("/api/assets/"+str(asset["id"])+"/history","POST",{"action":"Inspection","details":"Verified asset condition"})
        self.assertTrue(agent.request("/api/assets/"+str(asset["id"])+"/history"))
        notices=agent.request("/api/notifications")["items"]
        self.assertTrue(notices)
        requester.request("/api/notifications/"+str(notices[0]["id"])+"/read","POST",{},expected=404)
        agent.request("/api/notifications/read-all","POST",{})
        self.assertEqual(agent.request("/api/notifications")["unread"],0)
        self.assertFalse(requester.request("/api/sla/policy")["businessHours"])
        admin.request("/openapi/v1.json")
        requester.request("/openapi/v1.json",expected=403)
        # v1.0 workflow and privacy checks.
        import base64
        attachment= requester.request(f"/api/tickets/{ticket}/attachments","POST",{"name":"diagnostic.txt","data":base64.b64encode(b"Test diagnostic").decode()})
        self.assertEqual(agent.request(f"/api/tickets/{ticket}/attachments/{attachment['id']}"),b"Test diagnostic")
        second_requester=Client()
        other=admin.request("/api/admin/users","POST",{"email":"other@desk.local","password":"TestOnly!2026Strong","role":"Requester"},expected=201)
        second_requester.login("other@desk.local","TestOnly!2026Strong")
        second_requester.request(f"/api/tickets/{ticket}/attachments/{attachment['id']}",expected=404)
        requester.request(f"/api/tickets/{ticket}/attachments","POST",{"name":"test.html","data":"dGVzdA=="},expected=400)
        agent.request(f"/api/tickets/{ticket}/notes","POST",{"body":"Private diagnostic note"})
        requester.request(f"/api/tickets/{ticket}/notes",expected=403)
        self.assertNotIn("Private diagnostic note",json.dumps(requester.request(f"/api/tickets/{ticket}")))
        self.assertEqual(agent.request(f"/api/tickets/{ticket}/notes")[0]["body"],"Private diagnostic note")
        requester.request(f"/api/tickets/{ticket}/feedback","POST",{"rating":5},expected=400)
        updated=agent.request(f"/api/tickets/{ticket}")["ticket"]
        agent.request(f"/api/tickets/{ticket}","PATCH",{"status":"Resolved","priority":"High","assigneeId":agent_user["id"],"version":updated["version"]})
        requester.request(f"/api/tickets/{ticket}/feedback","POST",{"rating":5,"comment":"Helpful support"})
        requester.request(f"/api/tickets/{ticket}/feedback","POST",{"rating":4},expected=409)
        self.assertEqual(agent.request("/api/analytics")["averageRating"],5)
        self.assertGreaterEqual(agent.request("/api/analytics")["measured"],1)
        requester.request("/api/analytics",expected=403)
        requester.request(f"/api/tickets/{ticket}/analysis","POST",{"mode":"summary"},expected=403)
        agent.request(f"/api/tickets/{ticket}/analysis","POST",{"mode":"summary"},expected=503)
        self.assertTrue(any(c["status"]=="Resolved" for c in requester.request("/api/board")))
        self.assertFalse(second_requester.request("/api/search?q=Integration%20test%20ticket")["tickets"])
        self.assertFalse(requester.request("/api/search?q=Latitude")["assets"])
        self.assertTrue(agent.request("/api/search?q=Latitude")["assets"])
        agent.request("/api/admin/assignment-rules",expected=403)
        admin.request("/api/admin/assignment-rules/Network","PUT",{"assigneeId":agent_user["id"]})
        auto=requester.request("/api/tickets","POST",{"title":"Auto routing test","description":"An automated routing test case","category":"Network","priority":"Medium"},expected=201)["id"]
        self.assertEqual(agent.request(f"/api/tickets/{auto}")["ticket"]["assigneeId"],agent_user["id"])
        admin.request("/api/admin/assignment-rules/Network","PUT",{"assigneeId":None})
        # Security and account management
        self.assertEqual(anonymous.request("/api/ready")["status"],"ready")
        requester.request("/api/admin/security/audit",expected=403)
        agent.request("/api/admin/security/status",expected=403)
        status=admin.request("/api/admin/security/status")
        self.assertFalse(status["emailEnabled"])
        self.assertGreater(status["runtime"]["requests"],0)
        second.request("/api/account/password","POST",{"currentPassword":"incorrect","newPassword":"NewPassword!2026Strong"},expected=400)
        second.request("/api/account/password","POST",{"currentPassword":"TestOnly!2026Strong","newPassword":"NewPassword!2026Strong"})
        second.request("/api/auth/me",expected=401)
        second.login("second@desk.local","NewPassword!2026Strong")
        second.request("/api/auth/logout","POST",{})
        second.request("/api/auth/me",expected=401)
        audit=admin.request("/api/admin/security/audit")
        self.assertTrue(any("POST /api/admin/users"==a["operation"] for a in audit["items"]))
        self.assertTrue(any("/api/account/password" in a["operation"] for a in audit["items"]))
        self.assertNotIn("NewPassword!",json.dumps(audit))
        self.assertNotIn("TestOnly!",json.dumps(audit))
        for _ in range(10):
            requester.request("/api/assistant","POST",{"title":"Test","description":"Example request","useAi":False})
        requester.request("/api/assistant","POST",{"title":"Test","description":"Example request","useAi":False},expected=429)

if __name__=="__main__":
    for i in range(60):
        try:
            with urllib.request.urlopen(BASE+"/api/health",timeout=1) as r:
                if r.status==200: break
        except OSError: time.sleep(1)
    else: raise SystemExit("Local Relay server not reachable")
    unittest.main()
