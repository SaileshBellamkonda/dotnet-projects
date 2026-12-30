// Stands in for the unzip-stream package, which @actions/artifact imports for downloads only. This action uploads, and
// the real package depends on one (buffers) that declares no licence, so it must not be in the committed bundle.
module.exports = {
	Extract() {
		throw new Error('This bundle cannot extract archives: it only uploads artifacts.');
	},
};
