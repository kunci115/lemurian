// Prints the CoreGraphics window id of the process whose pid is in /tmp/lemurian-app.pid (used by shot.sh).
ObjC.import('CoreGraphics'); ObjC.import('Foundation');
var pid = parseInt(ObjC.unwrap($.NSString.stringWithContentsOfFileEncodingError('/tmp/lemurian-app.pid', $.NSUTF8StringEncoding, null)));
var list = ObjC.deepUnwrap(ObjC.castRefToObject($.CGWindowListCopyWindowInfo($.kCGWindowListOptionOnScreenOnly, 0)));
var out = '';
list.forEach(function(w){ if (w.kCGWindowOwnerPID === pid && w.kCGWindowLayer === 0) out = w.kCGWindowNumber; });
out;
