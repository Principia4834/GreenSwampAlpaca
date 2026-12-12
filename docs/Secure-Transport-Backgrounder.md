Yes. If **you control both the client application and the HTTPS REST API**, you have several options, and the best approach depends on whether the API is public-facing or only used by your own software.

## Option 1: Use a normal public TLS certificate (recommended)

This is what most commercial applications do.

### Server

Install a standard TLS certificate from:

- DigiCert
- Sectigo
- GlobalSign
- Let's Encrypt
- etc.

### Client

Do nothing special.

The HTTPS stack on Windows, Linux, macOS, Android, etc. validates the certificate using the operating system's trusted root store.

### Advantages

- No certificate deployment in the client.
- Automatic trust.
- Works with browsers and tools.
- Easy for third parties.

### Disadvantages

- Certificate renewal required.
- Costs money unless using Let's Encrypt.

------

## Option 2: Bundle your own CA certificate

This is common for closed ecosystems.

### Create

1. Create your own Root CA.
2. Issue a server certificate from that CA.

### Server

Install the issued server certificate.

### Client

Embed the CA public certificate in your application.

When connecting:



HttpClientHandler.ServerCertificateCustomValidationCallback



verify that:

- certificate chain is valid
- chain terminates in your embedded CA certificate

This is called **certificate pinning** or **private PKI trust**.

### Advantages

- No annual certificate cost.
- Complete control.
- Certificates can be long-lived.

### Disadvantages

- Only your software trusts the API.
- Browsers will warn.
- More responsibility for key management.

------

## Option 3: Pin the server certificate

Embed the exact server certificate or public key hash.

During connection:



Server certificate

↓

Extract public key

↓

Compare SHA256 hash

↓

Accept only if match



### Advantages

Very strong protection against:

- rogue CAs
- compromised trust stores
- man-in-the-middle attacks

### Disadvantages

When the server certificate changes:

- every client may need updating

unless you pin an intermediate key that remains stable.

------

# What happens during installation?

### Best practice

Normally:

**Nothing.**

For a public CA certificate, the installer does not need to touch certificates at all.

The server presents:



api.example.com



certificate over TLS.

Windows validates it automatically.

------

### If using a private CA

Installer may:

#### Option A

Install your CA into:



Local Machine

  Trusted Root Certification Authorities



Requires administrator rights.

#### Option B (usually better)

Do not touch the Windows certificate store.

Instead:

- ship your CA certificate with the application
- validate it yourself

This avoids:

- admin rights
- security concerns
- modifying user machines

------

# Should you buy a Code Signing Certificate as well?

Yes, but it is unrelated to HTTPS.

A code signing certificate:

- signs your EXE/MSI
- improves SmartScreen reputation
- proves the installer has not been modified

It does **not** secure the HTTPS API.

You typically need:



Code Signing Certificate

​    +

TLS/SSL Certificate



for a commercial desktop product.

------

# For your GreenSwampAlpaca-style application

Given that:

- you control the client
- you control the server
- users are installing your software

I would probably use either:

### Public API

Use:

- Let's Encrypt
- standard HTTPS validation

### Private API used only by your app

Use:

- your own CA
- embed the CA certificate
- validate it in HttpClient
- do not install anything into the Windows certificate store

That gives excellent security without requiring administrator privileges or certificate-store manipulation.

One question that affects the design: is the REST API hosted on **your internet server**, or is it running **locally on the user's PC/Raspberry Pi** and the client connects to `https://localhost` or a LAN address? The localhost/LAN case is handled quite differently and often benefits from a private CA approach.



+++++++++++++++++++++++++++++++++++++++++++++++++++++



I had a look at the current Alpaca documentation. The key point is that the Alpaca specification itself already accommodates HTTPS. The official Alpaca API documentation defines URLs as http(s)://host:port/path

The "(s)" explicitly indicates that Alpaca endpoints may be exposed over either HTTP or HTTPS. [[ascom-standards.org\]](https://ascom-standards.org/api/)

For example, the documentation shows typical URLs such as http://192.168.1.89:7843/api/v1/telescope/0/interfaceversion and describes the general format as `http(s)://host:port/path`. [[ascom-standards.org\]](https://ascom-standards.org/api/)

## The real challenge is certificate trust

For an application like GreenSwampAlpaca, running on [https://192.168.1.100:11111](https://192.168.1.100:11111/) or [https://greenswamp.local:11111](https://greenswamp.local:11111/) the protocol is easy. The hard part is getting client applications to trust the server certificate.

------

## Option 1 - Self-signed certificate

Server presents: CN=192.168.1.100 or CN=greenswamp.local certificate.

### Advantages

Easy.

### Problems

Every client will reject it by default.

This means:

- browsers warn
- HttpClient rejects
- ASCOM applications using standard TLS validation reject

unless they explicitly disable certificate validation. I would not recommend this for Alpaca interoperability.

------

## Option 2 - Private CA (my preferred approach)

### Installation

Your installer generates GreenSwamp Root CA once. Then issues GreenSwamp Server Certificate for the local machine.

Install the root CA into Trusted Root Certification Authorities on that machine.

### Result

Any software running on the same PC trusts:

[https://localhost](https://localhost/)

[https://greenswamp.local](https://greenswamp.local/)

immediately.

For other PCs on the LAN you would still need the CA installed. This works well when GreenSwamp is both client and server but is less attractive for third-party Alpaca clients.

------

## Option 3 - Device certificate plus certificate pinning

For your own client software only, this is often the cleanest design.

### Server

Ship a server certificate.

### Client

Embed the server public key hash. Validate in HttpClientHandler.ServerCertificateCustomValidationCallback



### Result

No CA installation required. Very secure. However:

- third-party Alpaca clients won't connect
- only your software can use HTTPS

This is fine if the API is private.

------

## Option 4 - Public CA certificate

Generally poor fit for Alpaca LAN devices.

Public CAs won't issue certificates for 192.168.x.x addresses.

They require publicly controlled DNS names. You would need something like observatory.example.com which is not typical for local telescope installations.

------

# The interoperability problem

The important question is:

> Do you want third-party Alpaca clients to connect over HTTPS?

If the answer is yes, then every such application must trust your certificate chain.

The Alpaca specification permits HTTPS, but it does not magically solve certificate trust. Different clients will have different TLS implementations and validation behaviour.

In practice many local-network Alpaca deployments continue to use http:// on a trusted LAN and rely on the fact that the network is private.

------

# What I would do for GreenSwampAlpaca

I would support both http:// and https:// simultaneously. For example:

[http://192.168.1.100:11111](http://192.168.1.100:11111/)

[https://192.168.1.100:11112](https://192.168.1.100:11112/)

Then:

- Existing Alpaca clients continue to work unchanged.
- Your own client can use HTTPS.
- Advanced users can enable HTTPS if desired.
- No interoperability is broken.

For the HTTPS implementation I would generate a local server certificate during installation and use either:

- a GreenSwamp private CA, or
- certificate pinning in GreenSwamp clients.

That is exactly the approach used by many locally-hosted products such as NAS appliances, home-automation controllers, and management interfaces operating on private LANs.

From an architectural perspective, for a telescope-control ecosystem where you own both ends of the connection, certificate pinning plus a parallel HTTP endpoint is probably the lowest-support-burden solution.

++++++++++++++++++++++++++++++++++++++

Yes, and in fact what you describe is probably the closest real-world model for GreenSwampAlpaca.

There is one important distinction though.

### What RDP actually does

When Windows Remote Desktop is enabled, Windows typically generates a machine-specific certificate and binds it to the RDP service.

When you first connect, the client sees:

> "I have received a certificate from this machine, but I don't already trust the issuer."

You get the warning: The identity of the remote computer cannot be verified. Do you want to connect anyway?

You can then:

- accept temporarily
- accept permanently
- install trust manually

After that, the connection proceeds without warnings.

The key point is that the certificate is being used primarily for:

- encryption
- machine identity persistence

rather than proving ownership via a public CA.

------

## This maps surprisingly well to Alpaca

Imagine GreenSwamp Server starts for the first time and generates GreenSwamp Server Certificate containing:

Machine GUID

Machine Name

Public Key

The server then advertises [https://192.168.1.123:11111](https://192.168.1.123:11111/) or [https://GREENSWAMP-PC:11111](https://greenswamp-pc:11111/) via Alpaca Discovery. An Alpaca client discovers it and attempts to connect. The client sees Unknown certificate and displays:

> The telescope server GREENSWAMP-PC presented a certificate that is not currently trusted.
>
> Fingerprint: AB:CD:EF...

Options:

- Trust Once

- Trust Always

- Cancel

Exactly like SSH and very similar to RDP.

------

## This is essentially "Trust On First Use"

Known as TOFU.

SSH has worked like this for decades. First connection Trust? then known device thereafter. If the certificate suddenly changes WARNING host key has changed which might indicate:

- reinstall
- server replacement
- attack

------

## Why it may be better than a CA

For a local observatory network Windows PC, Mini-PC on mount, Raspberry Pi or Dome controller you don't really have:

- DNS
- public domains
- public certificates

The CA model starts becoming cumbersome. TOFU avoids all of that. The workflow becomes

- Discover device

- Connect

- Accept certificate

- Remember certificate fingerprint

Done.

------

## How many astronomy applications already work

Many astronomy applications already behave similarly when connecting to unfamiliar hardware:

- INDI servers
- remote observatory systems
- IP cameras
- routers
- NAS devices

Most ship with self-signed certificate and the user chooses to trust it.

------

## Potential issue with generic Alpaca clients

The only catch is interoperability. Suppose NINA, SGP, Cartes du Ciel, TheSkyX or Sequence Generator all connect to your Alpaca server. Those clients may be using ordinary .NET HTTP stacks. If the certificate isn't trusted by Windows they may simply fail with SSL certificate validation failed without presenting any trust prompt.

Unlike SSH, there is no universal TOFU mechanism built into HTTPS. That means third-party clients probably won't do the friendly RDP-style experience automatically.

------

## A hybrid design could work very well

GreenSwamp Server HTTP port 11111, HTTPS port 11112. Advertise both. Your GreenSwamp client:

- HTTPS only

- TOFU certificate trust

Third-party Alpaca clients:

- HTTP

Everything continues to work. Advanced clients that support HTTPS can use it.

------

## An even nicer GreenSwamp approach

You could make the trust model explicit. First connection 

GreenSwamp Telescope Server Found

Computer:

OBSERVATORY-PI

Certificate fingerprint:

73:9A:42:...

[ Trust ]

[ Reject ]

When trusted store fingerprint locally. Future connection compare fingerprint and if different WARNING the telescope server certificate has changed.

This is exactly the security model used by:

- SSH
- Git over SSH
- many industrial control systems

and is arguably more appropriate for an observatory LAN than trying to build a full CA infrastructure.

My engineering instinct is that for GreenSwampAlpaca, a TOFU/fingerprint model is probably the sweet spot. It provides real protection against man-in-the-middle attacks on a local network, avoids certificate-store manipulation, works across Windows and Linux, and fits the appliance-style deployment common in astronomy. The only remaining question is whether the Alpaca specification or ASCOM discovery documents contain any guidance on advertising HTTPS endpoints separately from HTTP discovery. That is worth checking before finalising a design, because it affects how third-party Alpaca clients would discover and select the secure endpoint.

++++++++++++++++++++++++++++++++++



Yes, much more easily than with NINA, PHD2, CdC or SharpCap.

The key difference is that **you own both ends of the connection**.

## Your architecture

As I understand it:



GreenSwamp Server

  ├─ Alpaca REST API

  ├─ SignalR Hub

  ├─ Blazor Server UI

  └─ Kestrel HTTPS endpoint

Avalonia Client

  └─ Embedded WebView

​      └─ Connects to Blazor Server URL



So unlike a browser, the connection is being initiated by software you control.

------

## The first question: which WebView?

Avalonia can use:

- WebView2 on Windows
- WKWebView on macOS
- WebKitGTK on Linux

or one of the Avalonia WebView packages.

If you're using WebView2 (which I suspect on Windows), then certificate validation is largely performed by the underlying Edge/Chromium networking stack.

Without intervention:



[https://192.168.1.123:11111](https://192.168.1.123:11111/)



with a self-signed certificate will normally produce:



NET::ERR_CERT_AUTHORITY_INVALID



just like a browser.

------

## But you can implement TOFU

You don't need Windows certificate stores.

One approach would be:

### Step 1

Before opening the WebView:



Tcp/Tls connect

Obtain certificate

Extract fingerprint



### Step 2

Check:



Already trusted?



If not:



Server:

OBSERVATORY-PI

Certificate Fingerprint:

A1:B2:C3...

Trust this device?



### Step 3

Store:



{

  "Host":"OBSERVATORY-PI",

  "Fingerprint":"A1B2C3..."

}



locally.

### Step 4

Now allow normal operation.

------

## The practical difficulty

The WebView itself still needs to accept the certificate.

This is where implementation details matter.

There are two broad possibilities.

### Option A - Install trust

After user approval:



Trust certificate



you add:



GreenSwamp Root CA



to:



Current User

  Trusted Root CA



not machine-wide.

Then:



WebView

SignalR

HttpClient



all work automatically.

This is actually very similar to your RDP example.

------

### Option B - Intercept validation

Some WebView implementations expose:



CertificateRequested

ServerCertificateErrorDetected



style events.

If available, you can implement:



Trust Once

Trust Permanently



without touching the Windows certificate store.

Browsers do this internally.

Whether Avalonia's chosen WebView exposes enough hooks would need investigation.

------

## For Blazor Server specifically

The good news is that once HTTPS works:



HTTPS



and



SignalR over WSS



are essentially the same TLS session model.

If the certificate is accepted then:



Blazor Server



just works.

You don't need separate trust handling for SignalR.

The browser/WebView sees:



https://host/



and later:



wss://host/_blazor



using the same certificate.

------

## What I would do

If I were designing GreenSwamp now, I'd seriously consider a **local GreenSwamp CA**.

### Installation

Generate once:



GreenSwamp Root CA



Store private key locally.

Install CA into:



Current User

Trusted Root Certification Authorities



(no admin rights needed if installed into Current User).

### Runtime

Generate per-machine certificate:



CN=OBSERVATORY-PI

SAN=OBSERVATORY-PI

SAN=localhost

SAN=192.168.1.123



signed by GreenSwamp CA.

### Result

Everything works:

✅ Avalonia WebView

✅ SignalR

✅ HttpClient

✅ Browser access

✅ HTTPS Alpaca

✅ No certificate warnings

✅ Cross-platform conceptually (with platform-specific trust-store installation)

------

## The really attractive aspect

Because GreenSwamp is an installer-driven ecosystem, the user experience could be:



Installing GreenSwamp...



Installer asks:



Install GreenSwamp Local Certificate Authority?

Required for secure local HTTPS connections.



User clicks:



Yes



and never sees another certificate warning.

That's actually closer to how many enterprise applications, VPNs, NAS appliances and remote-management products operate.

### My conclusion

For your Avalonia + Blazor Server architecture, **TOFU is technically possible**, but I think a **GreenSwamp Root CA installed in the user's trust store is probably cleaner than pure TOFU**. Once trusted, WebView2, SignalR, HttpClient, browsers and even third-party HTTPS Alpaca clients all use the standard TLS validation path and simply work. A pure TOFU model is more natural for a custom protocol (like SSH), but HTTPS components such as WebViews and browsers generally prefer a conventional trusted certificate chain.



+++++++++++++++++++++++++++++++++++++++++++

Good point. With separate machines the design changes significantly.

Let's assume:



Machine A = Observatory Server PC

​      GreenSwamp Server

​      Blazor Server

​      Alpaca Server

Machine B = Client PC

​      Avalonia Client



Both are on:



192.168.1.x



LAN.

------

# Option 1 - Pure TOFU

## Server installation (Machine A)

Installer:

1. Generates a server private key.
2. Generates a self-signed server certificate.
3. Configures Kestrel:

[https://192.168.1.100:11112](https://192.168.1.100:11112/) or [https://OBS-SERVER:11112](https://obs-server:11112/)

1. Stores server.pfx locally.

Nothing is installed into any certificate store.

------

## Client installation (Machine B)

Installer Installs Avalonia Client only. No certificates. No CA. No Windows trust store changes.

------

## First connection

Client connects to: https://OBS-SERVER:11112](https://obs-server:11112/)

Client receives server certificate. Client computes SHA256 fingerprint Example:

3F:91:A5:...

User sees:

GreenSwamp Server Found

Name:

OBS-SERVER

Fingerprint:

3F:91:A5:...

Trust this server?

User clicks Trust

------

## Client stores

{

 "ServerName": "OBS-SERVER",

 "Fingerprint": "3F91A5..."

}

locally.Perhaps: %AppData%\GreenSwamp\ClientTrust.json

------

## Future connections

Client: connect

↓

Read certificate

↓

Compare fingerprint

↓

Match?

If yes:

Continue

If no WARNING server identity changed.



------

# Problem with WebView

The catch is your embedded browser. WebView2 does not automatically use your trust database. The browser still sees Self-signed certificate and may refuse navigation. Therefore pure TOFU often works brilliantly for:

Raw TLS

HttpClient

SignalR client

Custom protocols

but becomes awkward for embedded browsers because the browser wants a trusted certificate chain.

------

# Option 2 - GreenSwamp CA (my preferred architecture now)

This fits your client/server deployment much better.

------

## Machine A (Server)

Install GreenSwamp Server.

Installer:

### Generate CA

Once GreenSwamp Root CA

### Generate server certificate

CN=OBS-SERVER

SAN:

 OBS-SERVER

 localhost

 192.168.1.100

signed by GreenSwamp Root CA

### Configure HTTPS

Kestrel uses OBS-SERVER certificate



------

## Machine B (Client)

Install Avalonia Client.

Installer includes GreenSwamp Root CA (public cert only) no private key.

------

## Client installation

Installer places:

GreenSwamp Root CA into:

Current User

Trusted Root Certification Authorities

No admin rights typically required.

------

## Connection flow

Avalonia launches [https://OBS-SERVER:11112](https://obs-server:11112/) WebView validates certificate. Chain:

OBS-SERVER

   ↓

GreenSwamp Root CA

   ↓

Trusted

Result:

✅ HTTPS works

✅ Blazor works

✅ SignalR works

✅ WebView happy

✅ No certificate warning

------

# Even better: export trust package

Suppose observatory has:

- Server PC

- Laptop

- Warm-room PC

- Mini-PC

The server could expose: [http://OBS-SERVER/trust](http://obs-server/trust) or [https://OBS-SERVER/trust](https://obs-server/trust) containing GreenSwampRootCA.cer. Users could install trust manually if required. Exactly like many NAS devices and routers do.

------

# What I would probably implement

For GreenSwamp I would separate the roles:

## Server installer

Creates:

GreenSwamp Root CA

Stores private key only on server.

Creates:

Server certificate

signed by that CA.

------

## Client installer

Includes only:

GreenSwamp Root CA public certificate

Installs it into:

Current User

Trusted Root CA

No private keys.

No secrets.

------

## Runtime

Avalonia

​    ↓ HTTPS

WebView

​    ↓ HTTPS

Blazor Server

​    ↓ SignalR/WSS

Server

Everything uses normal TLS validation.

No browser hacks.

No certificate exception handling.

No WebView certificate interception.

No TOFU dialogs.

------

In fact, because your client is fundamentally a **browser-based UI inside Avalonia**, I think you've accidentally pushed yourself towards a proper CA-based solution. If the UI were a native Avalonia front-end using only `HttpClient`, I'd favour TOFU. Once a WebView is involved, making the certificate chain trusted by the operating system is usually the cleanest and most robust approach.

++++++++++++++++++++++++++++++++



**Potentially, yes, but only if the certificate chain is trusted by the client machine running NINA.**

The important detail is that NINA does **not** need to know anything about GreenSwamp certificates.

From NINA's perspective it simply does:



HTTPS connection

​    ↓

Windows TLS validation

​    ↓

Certificate trusted?



If the answer is yes, NINA should be happy.

------

## Example deployment

### Server machine



OBS-SERVER

192.168.1.100

GreenSwamp Root CA

  ↓

OBS-SERVER Certificate



Kestrel serves:



[https://OBS-SERVER:11112](https://obs-server:11112/)



or



[https://192.168.1.100:11112](https://192.168.1.100:11112/)



------

### Client machine running NINA

Installer has already installed:



GreenSwamp Root CA



into:



Current User

Trusted Root Certification Authorities



Now NINA connects:



[https://OBS-SERVER:11112](https://obs-server:11112/)



Windows validation does:



OBS-SERVER Certificate

   ↓

Issued by GreenSwamp Root CA

   ↓

GreenSwamp Root CA trusted

   ↓

Connection accepted



NINA never knows anything special happened.

------

## However there is a critical certificate issue

The certificate must contain the name NINA uses to connect.

Suppose NINA connects to:



[https://192.168.1.100:11112](https://192.168.1.100:11112/)



Then the certificate must contain:



SAN=192.168.1.100



Suppose NINA connects to:



[https://OBS-SERVER:11112](https://obs-server:11112/)



Then the certificate must contain:



SAN=OBS-SERVER



Modern TLS does **not** look at the Common Name anymore. It validates against the Subject Alternative Name (SAN) list.

------

## This is the hard part on LANs

IP addresses can change.

Imagine:



Today:

192.168.1.100



Tomorrow:



192.168.1.112



The certificate becomes invalid.

------

## Better approach

Use a stable hostname.

For example:



OBS-SERVER.local



or



OBS-SERVER



Certificate contains:



SAN=OBS-SERVER

SAN=OBS-SERVER.local



Then:



[https://OBS-SERVER.local:11112](https://obs-server.local:11112/)



continues to work even if DHCP changes the address.

------

## Alpaca Discovery may complicate things

This is the area I'd want to test.

Alpaca discovery typically returns:



{

  "AlpacaPort": 11111

}



and the discovering application knows the IP address of the responding device.

Many current clients then build URLs like:



[http://192.168.1.100:11111](http://192.168.1.100:11111/)



If a client automatically constructs the HTTPS URL from the discovered IP address:



[https://192.168.1.100:11112](https://192.168.1.100:11112/)



then your certificate must include that IP address in its SAN.

That can work, but makes certificate management more awkward.

------

## Therefore the real answer is

Assuming:

1. GreenSwamp Root CA is installed on the NINA machine.
2. The server certificate chains to that CA.
3. The certificate SAN matches the hostname/IP actually used.
4. NINA allows Alpaca HTTPS URLs (this would need actual testing).

Then **there is no technical reason NINA, SharpCap, CdC or PHD2 couldn't connect over HTTPS**. They would simply see a valid TLS certificate and proceed normally.

The biggest uncertainty is not TLS; it's whether those applications:

- offer HTTPS Alpaca connection configuration,
- preserve `https://` URLs internally, and
- handle Alpaca discovery in a way compatible with HTTPS endpoints.

If I were designing GreenSwamp, I would create a small proof-of-concept:

- GreenSwamp Server on Kestrel HTTPS only,
- GreenSwamp Root CA installed on a second PC,
- certificate SAN containing both hostname and IP,
- then test NINA first.

That experiment would answer in an afternoon whether the major Alpaca clients already support HTTPS transparently or whether there are hidden assumptions that Alpaca endpoints are always HTTP.